using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Forms.Integration;
using Microsoft.Win32;
using FntvWin.Core;
using FntvWin.Player;
using WinForms = System.Windows.Forms;

namespace FntvWin.App;

/// <summary>
/// 播放窗口：只负责 libmpv 视频渲染与播放/进度/解码逻辑；界面控件由 PlayerOverlay 透明窗口覆盖呈现。
/// 片源：云盘/STRM 用 direct_link，局域网本地文件用 media/range（不经过服务端转码）。
/// </summary>
public partial class PlayerWindow : Window
{
    private static readonly double[] Speeds = { 0.75, 1.0, 1.25, 1.5, 2.0 };

    private readonly App _app;
    private readonly List<PlaylistEntry> _playlist;
    private readonly long? _resumeOverride;
    private int _index;

    private WinForms.Panel? _panel;
    private MpvController? _mpv;
    private DispatcherTimer? _timer;
    private PlayerOverlay? _overlay;
    private PlayInfoData? _playInfo;
    private StreamResponseData? _stream;
    private PlaySource? _source;
    private ProgressReporter? _reporter;

    private bool _closing;
    private bool _isFullscreen;
    private bool _started;
    private bool _lastPaused;
    private bool _gpuFallbackNoted;
    private bool _muted;
    private int _decodeRetries;
    private int _volume;
    private double _lastPos;
    private DateTime _lastTickUtc = DateTime.MinValue;
    private DateTime _loadStartedUtc;
    private string _fallbackNote = "";
    private string _statusLine = "准备播放…";
    private string _hwdec = "";

    public PlayerWindow(App app, List<PlaylistEntry> playlist, int index, long? resumeOverride)
    {
        _app = app;
        _playlist = playlist;
        _index = index;
        _resumeOverride = resumeOverride;
        InitializeComponent();
        WindowChrome.Attach(this);
        _volume = Math.Clamp(app.Settings.Volume, 0, 100);
        Loaded += PlayerWindow_Loaded;
        Closed += (_, _) =>
        {
            try { _overlay?.Close(); } catch { }
            // 主窗口被隐藏到后台时，关闭播放窗口后重新显示主窗口
            try
            {
                if (!_app.IsExiting && _app.MainWindow is Window mw && !mw.IsVisible)
                    Dispatcher.BeginInvoke(new Action(() => _app.ShowOrActivate()));
            }
            catch { }
        };
    }

    private async void PlayerWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            _panel = new WinForms.Panel
            {
                Dock = WinForms.DockStyle.Fill,
                BackColor = System.Drawing.Color.Black,
                TabStop = false,
            };
            Host.Child = _panel;
            IntPtr hwnd = _panel.Handle;

            _mpv = new MpvController();
            _mpv.EndFile += OnEndFile;
            _mpv.LogMessage += OnMpvLog;
            _mpv.Initialize(hwnd.ToInt64(), _app.Settings);
            _mpv.SetProperty("volume", _volume.ToString(CultureInfo.InvariantCulture));

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _timer.Tick += Timer_Tick;
            _timer.Start();

            _overlay = new PlayerOverlay(this) { Owner = this };
            _overlay.Show();

            await PlayIndexAsync(_index, _resumeOverride);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "播放器初始化失败：" + ex.Message, "飞牛影视", MessageBoxButton.OK, MessageBoxImage.Error);
            Close();
        }
    }

    // ───────────────────────── 状态（供控件层读取） ─────────────────────────

    public bool IsClosing => _closing;
    public bool IsFullscreen => _isFullscreen;
    public bool Paused => _mpv?.IsPaused ?? true;
    public double TimePos => _mpv?.TimePos ?? double.NaN;

    public double Duration
    {
        get
        {
            double d = _mpv?.Duration ?? double.NaN;
            if (double.IsNaN(d) || d <= 0) d = _playInfo?.Item?.Duration ?? 0;
            return d;
        }
    }

    public bool HasPrev => _playlist.Count > 1 && _index > 0;
    public bool HasNext => _playlist.Count > 1 && _index < _playlist.Count - 1;
    public string MediaTitle => _playlist.Count == 0 ? "" : _playlist[Math.Clamp(_index, 0, _playlist.Count - 1)].Title;
    public string StatusLine => _statusLine;
    public int VolumePercent => _volume;
    public bool Muted => _muted;

    public double Speed
    {
        get
        {
            double s = _mpv?.GetDouble("speed") ?? 1.0;
            return double.IsNaN(s) || s <= 0 ? 1.0 : s;
        }
    }

    public string DecodeBadge
    {
        get
        {
            string hw = _hwdec ?? "";
            if (hw.Length == 0) return "加载中…";
            if (hw == "no") return "CPU 软解";
            return "硬解 · " + hw.ToUpperInvariant();
        }
    }

    public bool DecodeIsHardware => !string.IsNullOrWhiteSpace(_hwdec) && _hwdec != "no";

    public string AudioLabel
    {
        get
        {
            if (_mpv is null) return "音轨";
            string title = _mpv.GetProperty("current-tracks/audio/title") ?? "";
            string lang = _mpv.GetProperty("current-tracks/audio/lang") ?? "";
            string codec = _mpv.GetProperty("current-tracks/audio/codec") ?? "";
            if (title.Length == 0 && lang.Length == 0 && codec.Length == 0) return "音轨";
            string name = title.Length > 0 ? title : LangName(lang);
            string c = codec.Length > 0 ? " · " + codec.ToUpperInvariant() : "";
            return "音轨 · " + (name.Length > 0 ? name : "默认") + c;
        }
    }

    public string SubtitleLabel
    {
        get
        {
            if (_mpv is null) return "字幕 · 关";
            string title = _mpv.GetProperty("current-tracks/sub/title") ?? "";
            string lang = _mpv.GetProperty("current-tracks/sub/lang") ?? "";
            string codec = _mpv.GetProperty("current-tracks/sub/codec") ?? "";
            if (title.Length == 0 && lang.Length == 0 && codec.Length == 0) return "字幕 · 关";
            string name = title.Length > 0 ? title : LangName(lang);
            if (name.Length == 0) name = "默认";
            return "字幕 · " + name;
        }
    }

    public static string LangName(string lang) => lang.Trim().ToLowerInvariant() switch
    {
        "chi" or "zho" or "zh" or "chs" or "cht" => "中文",
        "eng" or "en" => "英语",
        "jpn" or "ja" => "日语",
        "kor" or "ko" => "韩语",
        "fra" or "fre" or "fr" => "法语",
        "deu" or "ger" or "de" => "德语",
        "spa" or "es" => "西班牙语",
        "rus" or "ru" => "俄语",
        "" => "",
        _ => lang,
    };

    // ───────────────────────── 控件层动作 ─────────────────────────

    public void TogglePlayPause() => _mpv?.TogglePause();

    public void SeekTo(double seconds)
    {
        if (_mpv is null || double.IsNaN(seconds)) return;
        _mpv.SeekAbsolute(Math.Max(0, seconds));
    }

    public void AdjustVolume(int delta)
    {
        _volume = Math.Clamp(_volume + delta, 0, 100);
        _mpv?.SetVolume(_volume);
        if (_muted && delta > 0)
        {
            _muted = false;
            _mpv?.SetProperty("mute", "no");
        }
    }

    public void SetVolumePercent(double percent)
    {
        _volume = (int)Math.Round(Math.Clamp(percent, 0, 100));
        _mpv?.SetVolume(_volume);
        if (_muted && _volume > 0)
        {
            _muted = false;
            _mpv?.SetProperty("mute", "no");
        }
    }

    public void ToggleMute()
    {
        _muted = !_muted;
        _mpv?.SetProperty("mute", _muted ? "yes" : "no");
    }

    public void CycleAudio() => _mpv?.CycleAudio();
    public void CycleSub() => _mpv?.CycleSub();

    public void CycleSpeed()
    {
        if (_mpv is null) return;
        double cur = Speed;
        int idx = 0;
        double best = double.MaxValue;
        for (int i = 0; i < Speeds.Length; i++)
        {
            double d = Math.Abs(Speeds[i] - cur);
            if (d < best) { best = d; idx = i; }
        }
        double next = Speeds[(idx + 1) % Speeds.Length];
        _mpv.SetProperty("speed", next.ToString("0.##", CultureInfo.InvariantCulture));
    }

    public void Navigate(int delta) => _ = NavigateAsync(delta);

    // ───────────────────────── 轨道 / 倍速列表（供控件层弹出列表使用） ─────────────────────────

    public sealed record TrackOption(string Id, string Type, string Title, string Lang, string Codec, string Channels, bool Selected, bool External);

    /// <summary>读取当前文件的音轨/字幕轨列表（mpv track-list）。type: "audio" 或 "sub"。</summary>
    public IReadOnlyList<TrackOption> GetTracks(string type)
    {
        var list = new List<TrackOption>();
        if (_mpv is null) return list;
        if (!int.TryParse(_mpv.GetProperty("track-list/count"), out int count)) return list;
        string cur = _mpv.GetProperty("current-tracks/" + type + "/id") ?? "";
        for (int i = 0; i < count; i++)
        {
            string p = $"track-list/{i}";
            string t = _mpv.GetProperty(p + "/type") ?? "";
            if (!string.Equals(t, type, StringComparison.OrdinalIgnoreCase)) continue;
            string id = _mpv.GetProperty(p + "/id") ?? "";
            if (id.Length == 0) continue;
            string title = _mpv.GetProperty(p + "/title") ?? "";
            string lang = _mpv.GetProperty(p + "/lang") ?? "";
            string codec = _mpv.GetProperty(p + "/codec") ?? "";
            string channels = _mpv.GetProperty(p + "/demux-channel-count") ?? _mpv.GetProperty(p + "/channels") ?? "";
            string layout = _mpv.GetProperty(p + "/demux-channels") ?? "";
            if (layout.Length == 0) layout = _mpv.GetProperty(p + "/channel-layout") ?? "";
            bool external = string.Equals(_mpv.GetProperty(p + "/external"), "yes", StringComparison.OrdinalIgnoreCase);
            bool selected = cur.Length > 0 && cur == id;
            list.Add(new TrackOption(id, t, title, lang, codec, string.IsNullOrWhiteSpace(layout) ? channels : layout, selected, external));
        }
        return list;
    }

    /// <summary>选择音轨/字幕轨；id 为 null 表示关闭该类型（字幕）。</summary>
    public void SelectTrack(string type, string? id)
    {
        if (_mpv is null) return;
        string value = string.IsNullOrEmpty(id) ? "no" : id!;
        _mpv.SetProperty(string.Equals(type, "audio", StringComparison.OrdinalIgnoreCase) ? "aid" : "sid", value);
    }

    public void SetSpeed(double speed)
    {
        if (_mpv is null) return;
        _mpv.SetProperty("speed", speed.ToString("0.##", CultureInfo.InvariantCulture));
    }

    public void ToggleFullscreen()
    {
        if (_isFullscreen)
        {
            _isFullscreen = false;
            WindowStyle = WindowStyle.SingleBorderWindow;
            WindowState = WindowState.Normal;
        }
        else
        {
            _isFullscreen = true;
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
        }
        // 窗口样式/状态切换后把激活归还给控件层，保证下一次鼠标点击立即生效
        Dispatcher.BeginInvoke(new Action(() => _overlay?.EnsureActive()));
    }

    public void LoadSubtitleFile()
    {
        if (_mpv is null) return;
        var dlg = new OpenFileDialog
        {
            Title = "选择字幕文件",
            Filter = "字幕文件|*.srt;*.ass;*.ssa;*.sub;*.vtt|所有文件|*.*",
        };
        if (dlg.ShowDialog(this) == true)
        {
            int err = _mpv.Command("sub-add", dlg.FileName, "select");
            if (err < 0) MessageBox.Show(this, "加载字幕失败（" + err + "）", "飞牛影视", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public bool HandleKey(Key key)
    {
        if (_mpv is null) return false;
        switch (key)
        {
            case Key.F11:
            case Key.F:
                ToggleFullscreen(); return true;
            case Key.Escape:
                if (_isFullscreen) { ToggleFullscreen(); return true; }
                if (!_closing) { Close(); return true; }
                return false;
            case Key.Space:
                _mpv.TogglePause(); return true;
            case Key.Left:
                _mpv.SeekRelative(-5); return true;
            case Key.Right:
                _mpv.SeekRelative(5); return true;
            case Key.Up:
                AdjustVolume(5); return true;
            case Key.Down:
                AdjustVolume(-5); return true;
            case Key.A:
                _mpv.CycleAudio(); return true;
            case Key.S:
                _mpv.CycleSub(); return true;
            case Key.M:
                ToggleMute(); return true;
            case Key.PageUp:
                Navigate(-1); return true;
            case Key.PageDown:
                Navigate(1); return true;
            default:
                return false;
        }
    }

    // ───────────────────────── 播放流程 ─────────────────────────

    private async Task PlayIndexAsync(int index, long? resumeOverride)
    {
        if (_app.Api is null || _mpv is null || _playlist.Count == 0) return;
        _index = Math.Clamp(index, 0, _playlist.Count - 1);
        var entry = _playlist[_index];
        Title = entry.Title + " · 飞牛影视";
        _statusLine = "获取播放信息…";
        _hwdec = "";
        _started = false;
        _decodeRetries = 0;
        _gpuFallbackNoted = false;
        _fallbackNote = "";
        _lastPaused = false;
        _lastTickUtc = DateTime.UtcNow;
        try
        {
            var piResp = await _app.Api.GetPlayInfoAsync(entry.Guid);
            if (!piResp.IsSuccess || piResp.Data is null)
            {
                _statusLine = "获取播放信息失败：" + piResp.Msg;
                return;
            }
            var pi = piResp.Data;
            string chosenMediaGuid = string.IsNullOrWhiteSpace(entry.MediaGuid) ? pi.MediaGuid : entry.MediaGuid!;
            var stResp = await _app.Api.GetStreamAsync(chosenMediaGuid);
            if (!stResp.IsSuccess || stResp.Data is null)
            {
                _statusLine = "获取流信息失败：" + stResp.Msg;
                return;
            }

            _playInfo = pi;
            _stream = stResp.Data;
            _source = _app.Api.ResolvePlaySource(pi, stResp.Data, chosenMediaGuid);

            long start = resumeOverride ?? pi.Ts;
            long dur = pi.Item?.Duration ?? 0;
            if (dur > 0 && start >= dur - 5) start = 0;

            _reporter = new ProgressReporter(_app.Api, pi, _app.Pending);
            _lastPos = start;
            _lastTickUtc = DateTime.UtcNow;
            _loadStartedUtc = DateTime.UtcNow;
            _mpv.Load(_source.Url, start, _source.HeaderFields);
            _statusLine = (_source.IsCloudDirect ? "云盘直链" : "局域网原画") + $" · 起点 {FormatTime(start)} · 加载中…";
        }
        catch (FnAuthException ex)
        {
            _statusLine = ex.Message;
            _ = MessageBox.Show(this, ex.Message, "飞牛影视", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            _statusLine = "播放失败：" + ex.Message;
        }
    }

    private void OnMpvLog(string text)
    {
        System.Diagnostics.Debug.WriteLine("[mpv] " + text);
    }

    private void OnEndFile(int reason, int error)
    {
        Dispatcher.BeginInvoke(new Action(async () =>
        {
            try
            {
                if (_closing) return;
                if (reason == 0) // EOF
                {
                    await FinalizeCurrentAsync(null, force: true, useDuration: true);
                    if (_index + 1 < _playlist.Count)
                    {
                        await Task.Delay(400);
                        if (!_closing) await PlayIndexAsync(_index + 1, null);
                    }
                    else
                    {
                        _statusLine = "播放结束";
                        await Task.Delay(600);
                        if (!_closing) Close();
                    }
                }
                else if (reason == 4) // ERROR
                {
                    if (_decodeRetries == 0 && _mpv is not null && _source is not null && _app.Settings.EffectiveHwdec != "no")
                    {
                        _decodeRetries = 1;
                        _mpv.SetProperty("hwdec", "no");
                        _hwdec = "no";
                        _mpv.Load(_source.Url, _lastPos, _source.HeaderFields);
                        _loadStartedUtc = DateTime.UtcNow;
                        _statusLine = "播放出错，已切换 CPU 软解重试…";
                    }
                    else
                    {
                        _statusLine = $"播放出错（reason={reason}, error={error}）";
                    }
                }
                else if (reason == 3) // QUIT
                {
                    Close();
                }
            }
            catch (Exception ex)
            {
                _statusLine = "播放异常：" + ex.Message;
            }
        }));
    }

    private async Task NavigateAsync(int delta)
    {
        int ni = _index + delta;
        if (_playlist.Count <= 1 || ni < 0 || ni >= _playlist.Count) return;
        await FinalizeCurrentAsync(null, force: true, useDuration: false);
        if (!_closing) await PlayIndexAsync(ni, null);
    }

    private async Task FinalizeCurrentAsync(double? pos, bool force = true, bool useDuration = false)
    {
        if (_reporter is null) return;
        double p = pos ?? (_mpv?.TimePos ?? double.NaN);
        if (double.IsNaN(p)) p = _lastPos;
        long? dur = null;
        if (useDuration && _playInfo?.Item is { Duration: > 0 } item)
        {
            p = item.Duration;
            dur = item.Duration;
        }
        try { await _reporter.ReportAsync(p, dur, force); }
        catch { }
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        if (_mpv is null || _closing || _playInfo is null) return;
        double pos = _mpv.TimePos;
        double dur = _mpv.Duration;
        if (double.IsNaN(dur) || dur <= 0) dur = _playInfo.Item?.Duration ?? 0;
        bool paused = _mpv.IsPaused;
        string hw = _mpv.HwdecCurrent;
        string codec = _mpv.VideoCodec;
        string vo = _mpv.VoCurrent;
        string drops = _mpv.GetProperty("frame-drop-count") ?? "?";
        string ddrops = _mpv.GetProperty("decoder-frame-drop-count") ?? "?";
        _hwdec = hw;

        if (!double.IsNaN(pos) && pos > 0)
        {
            if (!_started) _started = true;

            if (paused && !_lastPaused)
                _ = _reporter?.ReportAsync(pos, dur > 0 ? (long)dur : null, force: true);

            if (_lastTickUtc != DateTime.MinValue)
            {
                double elapsed = (DateTime.UtcNow - _lastTickUtc).TotalSeconds;
                double expected = _lastPaused ? _lastPos : _lastPos + Math.Min(elapsed, 2.0);
                if (_lastPos > 0 && Math.Abs(pos - expected) > 3.0)
                    _ = _reporter?.ReportAsync(pos, dur > 0 ? (long)dur : null, force: true);
            }

            if (!paused)
                _ = _reporter?.ReportAsync(pos, dur > 0 ? (long)dur : null, force: false);

            _lastPos = pos;
            _lastTickUtc = DateTime.UtcNow;
            _lastPaused = paused;
        }

        if (_started && !_gpuFallbackNoted && _app.Settings.HwdecMode == "gpu"
            && (string.IsNullOrEmpty(hw) || hw == "no")
            && (DateTime.UtcNow - _loadStartedUtc).TotalSeconds > 5)
        {
            _gpuFallbackNoted = true;
            _fallbackNote = " · ⚠ GPU 硬解未生效，当前 CPU 软解";
        }

        string codecShort = codec.Split('(')[0].Trim();
        if (string.IsNullOrEmpty(codecShort)) codecShort = "—";
        string fps = _mpv.GetDouble("estimated-vf-fps") is double f && !double.IsNaN(f) ? f.ToString("0.0") : "-";
        string wh = $"{_mpv.GetProperty("width") ?? "?"}x{_mpv.GetProperty("height") ?? "?"}";
        string tail = _source?.IsCloudDirect == true ? "云盘直链" : "局域网原画";
        _statusLine = $"hwdec={(hw.Length == 0 ? "…" : hw)} · vo={vo} · {codecShort} {wh} {fps}fps · 丢帧 {drops}/{ddrops} · {tail}{_fallbackNote}";
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_mpv is not null && HandleKey(e.Key)) e.Handled = true;
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_closing) return;
        _closing = true;
        try
        {
            _timer?.Stop();
            try { _overlay?.Close(); } catch { }
            if (_reporter is not null && _playInfo is not null)
            {
                double pos = _mpv?.TimePos ?? double.NaN;
                if (double.IsNaN(pos) || pos <= 0) pos = _lastPos;
                long dur = _playInfo.Item?.Duration ?? 0;
                var task = _reporter.ReportAsync(pos, dur > 0 ? dur : null, force: true);
                try { task.Wait(1500); } catch { }
            }
            _mpv?.Dispose();
            _mpv = null;
            try { Host.Child = null; } catch { }
        }
        catch { }
    }

    private static string FormatTime(long seconds)
    {
        if (seconds < 0) seconds = 0;
        var t = TimeSpan.FromSeconds(seconds);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }
}
