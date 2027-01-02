using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace FntvWin.App;

/// <summary>
/// 播放器控件层：独立透明窗口，覆盖在播放窗口客户区之上（绕过 WPF/WinForms 的 airspace 限制）。
/// 负责顶栏（标题/状态/硬解徽标）、底部控制条（进度、播放/切集、音量、音轨、字幕、倍速、全屏）与自动隐藏。
/// </summary>
public partial class PlayerOverlay : Window
{
    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);

    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;

    private readonly PlayerWindow _player;
    private readonly DispatcherTimer _timer;
    private bool _controlsVisible = true;
    private DateTime _lastActivityUtc = DateTime.UtcNow;
    private bool _closing;
    private bool _syncing;
    private HwndSource? _ownerSource;
    private HwndSource? _selfSource;

    private string _titleKey = "", _audioKey = "", _subKey = "", _speedKey = "";
    private bool _listOpen;
    private Button? _listAnchor;

    private static Brush PlayerBrush(string key)
        => Application.Current?.TryFindResource(key) as Brush ?? Brushes.White;

    public PlayerOverlay(PlayerWindow player)
    {
        _player = player;
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _timer.Tick += Timer_Tick;
        Loaded += Overlay_Loaded;
        Closed += Overlay_Closed;
    }

    // ───────────────────────── 生命周期与定位 ─────────────────────────

    private void Overlay_Loaded(object sender, RoutedEventArgs e)
    {
        _timer.Start();
        _player.LocationChanged += Player_BoundsChanged;
        _player.SizeChanged += Player_BoundsChanged;
        _player.StateChanged += Player_BoundsChanged;
        if (PresentationSource.FromVisual(_player) is HwndSource src)
        {
            _ownerSource = src;
            src.AddHook(OwnerWndProc);
        }
        if (PresentationSource.FromVisual(this) is HwndSource selfSrc)
        {
            _selfSource = selfSrc;
            selfSrc.AddHook(SelfWndProc);
        }
        SyncBounds();
        _lastActivityUtc = DateTime.UtcNow;
        UpdateFromPlayer(force: true);
        try { Activate(); Focus(); Keyboard.Focus(this); } catch { }
    }

    /// <summary>
    /// 控件层是 ShowActivated=False 的独立窗口：当播放窗口处于前台时，控件层处于“非活动”状态，
    /// WPF 会忽略首次点击（只用来激活窗口）。这里在鼠标进入/移动到控件层或按下时主动激活控件层，
    /// 保证任何一次点击都能直接命中控件。不拦截消息，正常命中测试与点击继续走 WPF。
    /// </summary>
    private IntPtr SelfWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg is 0x0200 or 0x0084 or 0x0021) // WM_MOUSEMOVE / WM_NCHITTEST / WM_MOUSEACTIVATE
        {
            if (!IsActive && IsVisible)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try { if (!IsActive && IsVisible) { Activate(); Focus(); Keyboard.Focus(this); } } catch { }
                }), DispatcherPriority.Input);
            }
        }
        else if (msg == 0x0201) // WM_LBUTTONDOWN：同步激活，确保本次点击被 WPF 处理
        {
            if (!IsActive && IsVisible)
            {
                try { Activate(); } catch { }
            }
        }
        return IntPtr.Zero;
    }

    /// <summary>播放窗口状态变化（如全屏切换）后重新拿回激活，避免首次点击被激活过程吞掉。</summary>
    public void EnsureActive()
    {
        try
        {
            if (IsVisible && !IsActive) { Activate(); Focus(); Keyboard.Focus(this); }
        }
        catch { }
    }

    private void Player_BoundsChanged(object? sender, EventArgs e) => SyncBounds();

    private IntPtr OwnerWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0047 || msg == 0x0003 || msg == 0x0005 || msg == 0x0018) // WINDOWPOSCHANGED / MOVE / SIZE / SHOWWINDOW
            SyncBounds();
        return IntPtr.Zero;
    }

    private void SyncBounds()
    {
        if (_closing || _syncing || !IsLoaded) return;
        _syncing = true;
        try
        {
            IntPtr ph = new WindowInteropHelper(_player).Handle;
            if (ph == IntPtr.Zero) return;
            if (IsIconic(ph) || _player.WindowState == WindowState.Minimized)
            {
                if (IsVisible) Hide();
                return;
            }
            if (!IsVisible && !_closing) Show();
            IntPtr oh = new WindowInteropHelper(this).Handle;
            if (oh == IntPtr.Zero) return;
            var pt = new POINT { X = 0, Y = 0 };
            if (!ClientToScreen(ph, ref pt)) return;
            if (!GetClientRect(ph, out RECT rc)) return;
            int w = rc.Right - rc.Left, h = rc.Bottom - rc.Top;
            if (w <= 0 || h <= 0) return;
            SetWindowPos(oh, IntPtr.Zero, pt.X, pt.Y, w, h, SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }
        catch { }
        finally { _syncing = false; }
    }

    private void Overlay_Closed(object? sender, EventArgs e) => Cleanup();

    private void Cleanup()
    {
        try { _timer.Stop(); } catch { }
        try
        {
            _player.LocationChanged -= Player_BoundsChanged;
            _player.SizeChanged -= Player_BoundsChanged;
            _player.StateChanged -= Player_BoundsChanged;
            if (_ownerSource is not null)
            {
                _ownerSource.RemoveHook(OwnerWndProc);
                _ownerSource = null;
            }
            if (_selfSource is not null)
            {
                _selfSource.RemoveHook(SelfWndProc);
                _selfSource = null;
            }
        }
        catch { }
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_closing) return;
        if (!_player.IsClosing)
        {
            // 覆盖层被单独关闭（如 Alt+F4）时，关闭整个播放窗口
            e.Cancel = true;
            Dispatcher.BeginInvoke(new Action(() => { try { _player.Close(); } catch { } }));
            return;
        }
        _closing = true;
        Cleanup();
    }

    // ───────────────────────── 状态刷新 ─────────────────────────

    private void Timer_Tick(object? sender, EventArgs e)
    {
        if (_closing) return;
        if (_player.IsClosing) { Close(); return; }

        UpdateFromPlayer(force: false);

        if (_controlsVisible && !_player.Paused && !Seek.IsDragging && !Volume.IsDragging && !_listOpen
            && (DateTime.UtcNow - _lastActivityUtc).TotalSeconds > 3.0)
        {
            HideControls();
        }
    }

    private void UpdateFromPlayer(bool force)
    {
        double pos = _player.TimePos, dur = _player.Duration;
        if (double.IsNaN(pos)) pos = 0;
        if (double.IsNaN(dur)) dur = 0;
        Seek.SetState(pos, dur);

        bool paused = _player.Paused;
        PlayIcon.Visibility = paused ? Visibility.Visible : Visibility.Collapsed;
        PauseIcon.Visibility = paused ? Visibility.Collapsed : Visibility.Visible;
        PrevBtn.IsEnabled = _player.HasPrev;
        NextBtn.IsEnabled = _player.HasNext;

        double vol = Math.Clamp(_player.VolumePercent, 0, 100);
        if (!Volume.IsDragging) Volume.SetValue(vol / 100.0);
        bool muted = _player.Muted || vol <= 0;
        VolWaves.Visibility = muted ? Visibility.Collapsed : Visibility.Visible;
        VolMuteX.Visibility = muted ? Visibility.Visible : Visibility.Collapsed;
        MuteBtn.ToolTip = muted ? "取消静音 (M)" : "静音 (M)";

        bool fs = _player.IsFullscreen;
        FsEnterIcon.Visibility = fs ? Visibility.Collapsed : Visibility.Visible;
        FsExitIcon.Visibility = fs ? Visibility.Visible : Visibility.Collapsed;
        FullBtn.ToolTip = fs ? "退出全屏 (F11)" : "全屏 (F11)";

        string t = _player.MediaTitle;
        if (force || !string.Equals(t, _titleKey, StringComparison.Ordinal)) { _titleKey = t; TitleText.Text = t; }

        string a = _player.AudioLabel;
        if (force || !string.Equals(a, _audioKey, StringComparison.Ordinal))
        {
            _audioKey = a;
            SetPill(AudioBtn, "audio", a);
            AudioBtn.ToolTip = a + "（点击切换，快捷键 A）";
        }

        string sub = _player.SubtitleLabel;
        if (force || !string.Equals(sub, _subKey, StringComparison.Ordinal))
        {
            _subKey = sub;
            SetPill(SubBtn, "sub", sub);
            SubBtn.ToolTip = sub + "（点击切换，快捷键 S）";
        }

        string spText = _player.Speed.ToString("0.0#", CultureInfo.InvariantCulture) + "x";
        if (force || !string.Equals(spText, _speedKey, StringComparison.Ordinal)) { _speedKey = spText; SetPill(SpeedBtn, "speed", spText); }

    }

    // ───────────────────────── 列表选择（音轨 / 字幕 / 倍速） ─────────────────────────

    private sealed record ListEntry(string Label, bool Selected, string HelpText, Action? OnClick, string? Icon = null);

    private void ShowAudioList()
    {
        var tracks = _player.GetTracks("audio");
        var items = new List<ListEntry>();
        foreach (var t in tracks)
            items.Add(new ListEntry(AudioTrackLabel(t), t.Selected, t.Selected ? "已选中" : "", () => _player.SelectTrack("audio", t.Id)));
        if (items.Count == 0) items.Add(new ListEntry("没有可切换的音轨", false, "", null));
        ShowList(AudioBtn, items);
    }

    private void ShowSubtitleList()
    {
        var tracks = _player.GetTracks("sub");
        bool anySelected = tracks.Any(t => t.Selected);
        var items = new List<ListEntry>
        {
            new("关闭字幕", !anySelected, !anySelected ? "已选中" : "", () => _player.SelectTrack("sub", null)),
        };
        foreach (var t in tracks)
            items.Add(new ListEntry(SubtitleTrackLabel(t), t.Selected, t.Selected ? "已选中" : "", () => _player.SelectTrack("sub", t.Id)));
        items.Add(new ListEntry("加载本地字幕文件…", false, "", () => _player.LoadSubtitleFile(), "subfile"));
        ShowList(SubBtn, items);
    }

    private void ShowSpeedList()
    {
        double cur = _player.Speed;
        var speeds = new[] { 0.5, 0.75, 1.0, 1.25, 1.5, 1.75, 2.0, 2.5, 3.0 };
        var items = speeds.Select(s =>
        {
            bool sel = Math.Abs(cur - s) < 0.01;
            return new ListEntry(s.ToString("0.0#", CultureInfo.InvariantCulture) + "x", sel, sel ? "已选中" : "", () => _player.SetSpeed(s));
        }).ToList();
        ShowList(SpeedBtn, items);
    }

    private void ShowList(Button anchor, List<ListEntry> entries)
    {
        if (_listOpen && ReferenceEquals(_listAnchor, anchor))
        {
            CloseList();
            return;
        }
        _listOpen = true;
        _listAnchor = anchor;
        ListItems.Children.Clear();
        foreach (var e in entries)
        {
            var btn = new Button
            {
                Style = (Style)FindResource("PlayerListItemButton"),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
            };
            System.Windows.Automation.AutomationProperties.SetName(btn, e.Label);
            if (!string.IsNullOrEmpty(e.HelpText)) System.Windows.Automation.AutomationProperties.SetHelpText(btn, e.HelpText);
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (!string.IsNullOrEmpty(e.Icon))
            {
                var icon = MakePillIcon(e.Icon!);
                icon.Margin = new Thickness(0, 0, 7, 0);
                Grid.SetColumn(icon, 0);
                grid.Children.Add(icon);
            }
            var tb = new TextBlock
            {
                Text = e.Label,
                FontSize = 13,
                Foreground = PlayerBrush("PlayerText"),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 330,
            };
            if (e.Selected)
            {
                tb.FontWeight = FontWeights.SemiBold;
                tb.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            }
            Grid.SetColumn(tb, 1);
            grid.Children.Add(tb);
            if (e.Selected)
            {
                var chk = new TextBlock { Text = "✓", FontSize = 13, Margin = new Thickness(16, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center };
                chk.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
                Grid.SetColumn(chk, 2);
                grid.Children.Add(chk);
            }
            btn.Content = grid;
            var entry = e;
            btn.Click += (_, _) =>
            {
                CloseList();
                try { entry.OnClick?.Invoke(); } catch { }
                ShowControls();
            };
            ListItems.Children.Add(btn);
        }
        _lastActivityUtc = DateTime.UtcNow;
        PositionList(anchor);
    }

    private void PositionList(Button anchor)
    {
        ListPanel.BeginAnimation(UIElement.OpacityProperty, null);
        ListPanel.Visibility = Visibility.Visible;
        ListPanel.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(130)));
        Root.UpdateLayout();
        ListPanel.UpdateLayout();
        var p = anchor.TranslatePoint(new Point(0, 0), Root);
        double right = Math.Max(8, Root.ActualWidth - (p.X + anchor.ActualWidth));
        // 底边对齐到整个控制条（含进度条）上方，避免压住进度条
        double barTop = ControlsBar.TranslatePoint(new Point(0, 0), Root).Y;
        double bottom = Math.Max(8, Root.ActualHeight - barTop + 8);
        ListPanel.Margin = new Thickness(0, 0, right, bottom);
        ListPanel.UpdateLayout();
        var lp = ListPanel.TranslatePoint(new Point(0, 0), Root);
        if (lp.X < 8)
        {
            double newRight = Math.Max(8, Root.ActualWidth - 8 - ListPanel.ActualWidth);
            ListPanel.Margin = new Thickness(0, 0, newRight, ListPanel.Margin.Bottom);
        }
        if (lp.Y < 8)
        {
            double newBottom = Math.Max(8, Root.ActualHeight - 8 - ListPanel.ActualHeight);
            ListPanel.Margin = new Thickness(0, 0, ListPanel.Margin.Right, newBottom);
        }
    }

    private void CloseList()
    {
        if (!_listOpen && ListPanel.Visibility != Visibility.Visible) return;
        _listOpen = false;
        _listAnchor = null;
        ListPanel.Visibility = Visibility.Collapsed;
        ListItems.Children.Clear();
        _lastActivityUtc = DateTime.UtcNow;
    }

    private static string AudioTrackLabel(PlayerWindow.TrackOption t)
    {
        string name = !string.IsNullOrWhiteSpace(t.Title) ? t.Title : PlayerWindow.LangName(t.Lang);
        if (string.IsNullOrWhiteSpace(name)) name = "默认音轨";
        var parts = new List<string> { name };
        if (!string.IsNullOrWhiteSpace(t.Codec)) parts.Add(t.Codec.ToUpperInvariant());
        string ch = ChannelText(t.Channels);
        if (ch.Length > 0) parts.Add(ch);
        return string.Join(" · ", parts);
    }

    private static string SubtitleTrackLabel(PlayerWindow.TrackOption t)
    {
        string name = !string.IsNullOrWhiteSpace(t.Title) ? t.Title : PlayerWindow.LangName(t.Lang);
        if (string.IsNullOrWhiteSpace(name)) name = "默认字幕";
        var parts = new List<string> { name };
        if (!string.IsNullOrWhiteSpace(t.Codec)) parts.Add(t.Codec.ToUpperInvariant());
        if (t.External) parts.Add("外挂");
        return string.Join(" · ", parts);
    }

    private static string ChannelText(string channels)
    {
        if (string.IsNullOrWhiteSpace(channels)) return "";
        int i = channels.IndexOf('(');
        return (i > 0 ? channels[..i] : channels).Trim();
    }

    private static void SetPill(Button btn, string kind, string text)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(MakePillIcon(kind));
        sp.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 12,
            Foreground = PlayerBrush("PlayerText"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 110,
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });
        // 下拉箭头，提示可展开列表选择
        sp.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 2,4 L 6,8 L 10,4"),
            Stroke = PlayerBrush("PlayerText"),
            StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 10,
            Height = 10,
            Stretch = Stretch.Uniform,
            Margin = new Thickness(7, 1, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });
        btn.Content = sp;
    }

    /// <summary>pill 小图标（24 网格、圆角线性风格）：音轨=均衡器条，字幕=圆角字幕框，字幕文件=字幕框+加号，倍速=仪表盘。</summary>
    private static FrameworkElement MakePillIcon(string kind)
    {
        var canvas = new Canvas { Width = 24, Height = 24 };
        void Add(string data, double thickness)
        {
            canvas.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(data),
                Stroke = PlayerBrush("PlayerText"),
                StrokeThickness = thickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
            });
        }
        switch (kind)
        {
            case "audio":
                Add("M 6,13 V 10 M 12,16.5 V 7.5 M 18,13.5 V 10.5", 2.4);
                break;
            case "sub":
                Add("M 6,6 H 18 Q 20,6 20,8 V 16 Q 20,18 18,18 H 6 Q 4,18 4,16 V 8 Q 4,6 6,6 Z M 7,11 H 12.5 M 7,14.5 H 10.5 M 14,14.5 H 17", 1.6);
                break;
            case "subfile":
                Add("M 5,6.5 H 15 Q 17,6.5 17,8.5 V 11 M 5,6.5 Q 3,6.5 3,8.5 V 15.5 Q 3,17.5 5,17.5 H 11.5 M 5.5,11 H 12 M 5.5,14 H 9.5", 1.6);
                Add("M 18.5,13.5 V 19.5 M 15.5,16.5 H 21.5", 2.0);
                break;
            case "speed":
                Add("M 4.5,16.5 A 8,8 0 1 1 19.5,16.5 M 12,13.5 L 16,9.5", 1.8);
                break;
        }
        return new Viewbox { Width = 14, Height = 14, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
    }

    // ───────────────────────── 控制层显隐 ─────────────────────────

    private void ShowControls()
    {
        _lastActivityUtc = DateTime.UtcNow;
        if (_controlsVisible) return;
        _controlsVisible = true;
        Chrome.IsHitTestVisible = true;
        Root.Cursor = Cursors.Arrow;
        Chrome.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160)));
    }

    private void HideControls()
    {
        if (!_controlsVisible) return;
        _controlsVisible = false;
        Chrome.IsHitTestVisible = false;
        Root.Cursor = Cursors.None;
        Chrome.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(140)));
    }

    private void ResetActivity() => _lastActivityUtc = DateTime.UtcNow;

    // ───────────────────────── 鼠标 / 键盘 ─────────────────────────

    private void Root_MouseMove(object sender, MouseEventArgs e) => ShowControls();

    private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_listOpen)
        {
            CloseList();
            e.Handled = true;
            return;
        }
        _lastActivityUtc = DateTime.UtcNow;
        if (e.ClickCount == 2)
        {
            _player.ToggleFullscreen();
            e.Handled = true;
            return;
        }
        if (!_controlsVisible)
        {
            ShowControls();
            e.Handled = true;
            return;
        }
        _player.TogglePlayPause();
        e.Handled = true;
    }

    private void Root_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        _player.AdjustVolume(e.Delta > 0 ? 5 : -5);
        ShowControls();
        e.Handled = true;
    }

    private void Bar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _lastActivityUtc = DateTime.UtcNow;
        e.Handled = true;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _listOpen)
        {
            CloseList();
            e.Handled = true;
            return;
        }
        if (_player.HandleKey(e.Key))
        {
            e.Handled = true;
            _lastActivityUtc = DateTime.UtcNow;
        }
    }

    // ───────────────────────── 控件事件 ─────────────────────────

    private void Back_Click(object sender, RoutedEventArgs e) => _player.Close();

    private void PlayPause_Click(object sender, RoutedEventArgs e)
    {
        _player.TogglePlayPause();
        ShowControls();
    }

    private void Prev_Click(object sender, RoutedEventArgs e)
    {
        _player.Navigate(-1);
        ShowControls();
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        _player.Navigate(1);
        ShowControls();
    }

    private void Mute_Click(object sender, RoutedEventArgs e)
    {
        _player.ToggleMute();
        ShowControls();
    }

    private void Audio_Click(object sender, RoutedEventArgs e)
    {
        ShowAudioList();
        ShowControls();
    }

    private void Sub_Click(object sender, RoutedEventArgs e)
    {
        ShowSubtitleList();
        ShowControls();
    }

    private void Speed_Click(object sender, RoutedEventArgs e)
    {
        ShowSpeedList();
        ShowControls();
    }

    private void Fullscreen_Click(object sender, RoutedEventArgs e)
    {
        _player.ToggleFullscreen();
        ShowControls();
    }

    private void Seek_SeekRequested(double seconds)
    {
        _player.SeekTo(seconds);
        _lastActivityUtc = DateTime.UtcNow;
    }

    private void Volume_ValueChanged(double value)
    {
        _player.SetVolumePercent(value * 100.0);
        _lastActivityUtc = DateTime.UtcNow;
    }
}
