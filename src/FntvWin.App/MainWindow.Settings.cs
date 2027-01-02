using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FntvWin.Core;
using Microsoft.Win32;

namespace FntvWin.App;

/// <summary>主窗口内嵌设置页（BatteryHub 约定：无独立设置窗、无确定/取消，改动即时保存生效）与更新、窗口记忆逻辑。</summary>
public partial class MainWindow
{
    private UpdateInfo? _updateInfo;
    private bool _checkingUpdate, _installingUpdate, _settingsAutoChecked, _settingsInit;

    // ───────────────────────── 窗口位置 / 大小记忆 ─────────────────────────

    private void RestoreWindowBounds()
    {
        var s = _app.Settings;
        if (s.MainWinW >= (int)MinWidth && s.MainWinH >= (int)MinHeight)
        {
            Width = Math.Max(MinWidth, s.MainWinW);
            Height = Math.Max(MinHeight, s.MainWinH);
            WindowStartupLocation = WindowStartupLocation.Manual;
            if (s.MainWinX != int.MinValue && s.MainWinY != int.MinValue)
            {
                double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;
                double vw = SystemParameters.VirtualScreenWidth, vh = SystemParameters.VirtualScreenHeight;
                if (s.MainWinX < vl + vw - 80 && s.MainWinX + s.MainWinW > vl + 80 && s.MainWinY < vt + vh - 60 && s.MainWinY + s.MainWinH > vt + 60)
                {
                    Left = s.MainWinX;
                    Top = s.MainWinY;
                }
            }
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
        if (s.MainWinMax) WindowState = WindowState.Maximized;
    }

    private void ScheduleSaveWindow()
    {
        if (!_windowReady) return;
        _windowSaveTimer?.Stop();
        _windowSaveTimer?.Start();
    }

    private void SaveWindowState()
    {
        try
        {
            var s = _app.Settings;
            var b = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            if (!b.IsEmpty && b.Width >= MinWidth && b.Height >= MinHeight)
            {
                s.MainWinX = (int)Math.Round(b.Left);
                s.MainWinY = (int)Math.Round(b.Top);
                s.MainWinW = (int)Math.Round(b.Width);
                s.MainWinH = (int)Math.Round(b.Height);
            }
            s.MainWinMax = WindowState == WindowState.Maximized;
            _app.Store.Save(s);
        }
        catch { }
    }

    private void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Max_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        try
        {
            if (MaxBtn is not null)
            {
                MaxBtn.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
                MaxBtn.ToolTip = WindowState == WindowState.Maximized ? "还原" : "最大化";
                System.Windows.Automation.AutomationProperties.SetName(MaxBtn, WindowState == WindowState.Maximized ? "还原" : "最大化");
            }
            // WindowChrome 无边框最大化时窗口矩形会外扩约 resize border，内容内缩补偿以完全贴合屏幕
            if (RootGrid is not null)
                RootGrid.Margin = WindowState == WindowState.Maximized ? new Thickness(4) : new Thickness(0);
        }
        catch { }
        ScheduleSaveWindow();
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        SaveWindowState();
        if (_app.IsExiting || _allowClose) return;
        // 关闭按钮 / Esc：隐藏到后台（单实例再次启动 exe 可唤起），正在播放的窗口保持独立
        foreach (Window w in Application.Current.Windows)
        {
            if (w is PlayerWindow && ReferenceEquals(w.Owner, this)) w.Owner = null;
        }
        e.Cancel = true;
        Hide();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_inSettings) { LeaveSettings(); e.Handled = true; return; }
            if (DetailView.Visibility == Visibility.Visible) { DetailBack_Click(sender, new RoutedEventArgs()); e.Handled = true; return; }
            Close(); // 隐藏到后台
            e.Handled = true;
        }
        else if (e.Key == Key.F5)
        {
            Refresh_Click(sender, new RoutedEventArgs());
            e.Handled = true;
        }
    }

    private void ResetWindow_Click(object sender, RoutedEventArgs e)
    {
        var s = _app.Settings;
        s.MainWinX = int.MinValue;
        s.MainWinY = int.MinValue;
        s.MainWinW = 0;
        s.MainWinH = 0;
        s.MainWinMax = false;
        _app.Store.Save(s);
        WindowState = WindowState.Normal;
        Width = 1400;
        Height = 880;
        Left = SystemParameters.WorkArea.Left + (SystemParameters.WorkArea.Width - Width) / 2;
        Top = SystemParameters.WorkArea.Top + (SystemParameters.WorkArea.Height - Height) / 2;
        ShowToast("已重置窗口位置与大小");
    }

    private void ExitApp_Click(object sender, RoutedEventArgs e)
    {
        SaveWindowState();
        _app.ExitApp();
    }

    // ───────────────────────── 设置页进入 / 离开 ─────────────────────────

    private void ShowSettings()
    {
        if (_inSettings) return;
        if (DetailView.Visibility == Visibility.Visible)
        {
            _prevDetail = true;
        }
        else
        {
            _prevDetail = false;
            _savedBrowseTitle = HeaderText.Text;
            _savedBrowseSub = SubHeaderText.Text;
        }
        _inSettings = true;
        BrowseView.Visibility = Visibility.Collapsed;
        DetailView.Visibility = Visibility.Collapsed;
        SettingsView.Visibility = Visibility.Visible;
        SearchBoxWrap.Visibility = Visibility.Collapsed;
        SortCombo.Visibility = Visibility.Collapsed;
        HeaderText.Text = "设置";
        SubHeaderText.Text = "外观 · 播放与解码 · 更新 · 账号与关于";
        UpdateNavChecked();
        RefreshSettingsUi();
        _ = AutoCheckUpdateOnceAsync();
    }

    private void ExitSettingsUi()
    {
        if (!_inSettings) return;
        _inSettings = false;
        SettingsView.Visibility = Visibility.Collapsed;
        SearchBoxWrap.Visibility = Visibility.Visible;
    }

    private void LeaveSettings()
    {
        if (!_inSettings) return;
        _inSettings = false;
        SettingsView.Visibility = Visibility.Collapsed;
        SearchBoxWrap.Visibility = Visibility.Visible;
        SortCombo.Visibility = _prevDetail ? Visibility.Collapsed : (_mode == ViewMode.Library ? Visibility.Visible : Visibility.Collapsed);
        if (_prevDetail && _detailItem is not null)
        {
            DetailView.Visibility = Visibility.Visible;
            BrowseView.Visibility = Visibility.Collapsed;
            HeaderText.Text = _detailHeaderTitle;
            SubHeaderText.Text = _detailHeaderSub;
        }
        else
        {
            BrowseView.Visibility = Visibility.Visible;
            DetailView.Visibility = Visibility.Collapsed;
            HeaderText.Text = _savedBrowseTitle;
            SubHeaderText.Text = _savedBrowseSub;
        }
        UpdateNavChecked();
    }

    /// <summary>系统明暗变化时由 App 调用（仅 themeMode=system 时）。</summary>
    public void OnSystemThemeChanged()
    {
        try
        {
            _settingsInit = true;
            try { RefreshThemeUi(); } finally { _settingsInit = false; }
        }
        catch { }
    }

    // ───────────────────────── 设置页初始化与即时保存 ─────────────────────────

    private void InitSettingsPage()
    {
        _settingsInit = true;
        try
        {
            VersionText.Text = "v" + UpdateService.CurrentVersionText;
            RefreshSettingsUiCore();
            LoadPlaySettingsUi();
        }
        finally { _settingsInit = false; }
        UpdateInfoText();
    }

    private void RefreshSettingsUi()
    {
        _settingsInit = true;
        try
        {
            RefreshSettingsUiCore();
            LoadPlaySettingsUi();
        }
        finally { _settingsInit = false; }
        UpdateInfoText();
    }

    private void RefreshThemeUi()
    {
        bool light = ThemeManager.EffectiveLight;
        var list = light ? ThemeManager.LightPalettes : ThemeManager.DarkPalettes;
        string curId = light ? _app.Settings.ThemeLight : _app.Settings.ThemeDark;
        ThemeCombo.ItemsSource = list.Select(p => p.Name + (p.Dark ? " · 深色" : " · 浅色")).ToList();
        int idx = 0;
        for (int i = 0; i < list.Count; i++)
            if (string.Equals(list[i].Id, curId, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
        ThemeCombo.SelectedIndex = idx;
        ThemeKindText.Text = light ? "浅色 · 14 套色板（BatteryHub）" : "深色 · 14 套色板（BatteryHub）";
    }

    private void RefreshSettingsUiCore()
    {
        var s = _app.Settings;
        ModeSystemRadio.IsChecked = s.ThemeMode == "system";
        ModeDarkRadio.IsChecked = s.ThemeMode == "dark";
        ModeLightRadio.IsChecked = s.ThemeMode == "light";
        RefreshThemeUi();
        SettingsAccountText.Text = string.IsNullOrEmpty(s.Username) ? "未登录" : $"{s.Username} · {s.ServerUrl}";
        AccountText.Text = s.Username;
        ServerText.Text = s.ServerUrl;
    }

    private void LoadPlaySettingsUi()
    {
        var s = _app.Settings;
        ModeCombo.SelectedIndex = s.HwdecMode switch { "gpu" => 1, "cpu" => 2, _ => 0 };
        GpuCombo.SelectedIndex = Math.Max(0, Array.FindIndex(new[] { "d3d11va", "nvdec", "qsv", "dxva2" }, x => string.Equals(x, s.HwdecGpu, StringComparison.OrdinalIgnoreCase)));
        VoCombo.SelectedIndex = string.Equals(s.Vo, "gpu", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        LoadGpuAdapterList();
        CacheBox.Text = s.CacheMb.ToString();
        VolumeBox.Text = s.Volume.ToString();
        SettingsHint.Text = "";
    }

    private void ThemeMode_Click(object sender, RoutedEventArgs e)
    {
        if (_settingsInit) return;
        if (sender is RadioButton rb && rb.IsChecked != true) return;
        string mode = ReferenceEquals(sender, ModeDarkRadio) ? "dark" : ReferenceEquals(sender, ModeLightRadio) ? "light" : "system";
        var s = _app.Settings;
        if (s.ThemeMode == mode) return;
        s.ThemeMode = mode;
        _app.Store.Save(s);
        ThemeManager.ApplyFromSettings(s);
        _settingsInit = true;
        try { RefreshThemeUi(); } finally { _settingsInit = false; }
    }

    private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_settingsInit) return;
        int i = ThemeCombo.SelectedIndex;
        if (i < 0) return;
        var list = ThemeManager.EffectiveLight ? ThemeManager.LightPalettes : ThemeManager.DarkPalettes;
        if (i >= list.Count) return;
        var s = _app.Settings;
        if (ThemeManager.EffectiveLight) s.ThemeLight = list[i].Id;
        else s.ThemeDark = list[i].Id;
        _app.Store.Save(s);
        ThemeManager.ApplyFromSettings(s);
    }

    private void ModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_settingsInit) return;
        var s = _app.Settings;
        s.HwdecMode = ModeCombo.SelectedIndex switch { 1 => "gpu", 2 => "cpu", _ => "auto" };
        _app.Store.Save(s);
        UpdateInfoText();
    }

    private void GpuCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_settingsInit) return;
        var s = _app.Settings;
        s.HwdecGpu = new[] { "d3d11va", "nvdec", "qsv", "dxva2" }[Math.Clamp(GpuCombo.SelectedIndex, 0, 3)];
        _app.Store.Save(s);
        UpdateInfoText();
    }

    private void VoCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_settingsInit) return;
        var s = _app.Settings;
        s.Vo = VoCombo.SelectedIndex == 1 ? "gpu" : "gpu-next";
        _app.Store.Save(s);
        UpdateInfoText();
    }

    /// <summary>枚举注册表中的显示适配器名称（DriverDesc），用于“首选显卡”下拉列表。</summary>
    private static List<string> GetGpuAdapters()
    {
        var list = new List<string>();
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (k is not null)
            {
                foreach (var sub in k.GetSubKeyNames())
                {
                    if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
                    try
                    {
                        using var sk = k.OpenSubKey(sub);
                        if (sk?.GetValue("DriverDesc") is string desc && !string.IsNullOrWhiteSpace(desc) && !list.Contains(desc))
                            list.Add(desc);
                    }
                    catch { }
                }
            }
        }
        catch { }
        return list;
    }

    private void LoadGpuAdapterList()
    {
        var items = new List<string> { "自动（由 mpv 选择）" };
        items.AddRange(GetGpuAdapters());
        string cur = _app.Settings.PreferredGpu ?? "";
        if (!string.IsNullOrWhiteSpace(cur) && !items.Skip(1).Contains(cur)) items.Add(cur);
        GpuAdapterCombo.ItemsSource = items;
        int idx = 0;
        if (!string.IsNullOrWhiteSpace(cur))
            for (int i = 1; i < items.Count; i++)
                if (string.Equals(items[i], cur, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
        GpuAdapterCombo.SelectedIndex = idx;
    }

    private void GpuAdapter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_settingsInit) return;
        int i = GpuAdapterCombo.SelectedIndex;
        string val = i <= 0 ? "" : (GpuAdapterCombo.SelectedItem as string ?? "");
        var s = _app.Settings;
        if (val == s.PreferredGpu) return;
        s.PreferredGpu = val;
        _app.Store.Save(s);
        UpdateInfoText();
    }

    private void PlayBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ApplyPlayTextBoxes();
            Keyboard.ClearFocus();
            e.Handled = true;
        }
    }

    private void PlayBox_LostFocus(object sender, RoutedEventArgs e) => ApplyPlayTextBoxes();

    private void ApplyPlayTextBoxes()
    {
        if (_settingsInit) return;
        var s = _app.Settings;
        bool cacheOk = int.TryParse((CacheBox.Text ?? "").Trim(), out int cache) && cache >= 64 && cache <= 4096;
        bool volOk = int.TryParse((VolumeBox.Text ?? "").Trim(), out int vol) && vol >= 0 && vol <= 150;
        if (!cacheOk || !volOk)
        {
            SettingsHint.Text = !cacheOk ? "缓存上限需为 64–4096 的整数，该项未保存" : "默认音量需为 0–150 的整数，该项未保存";
            return;
        }
        SettingsHint.Text = "";
        bool changed = false;
        if (cache != s.CacheMb) { s.CacheMb = cache; changed = true; }
        if (vol != s.Volume) { s.Volume = vol; changed = true; }
        if (changed)
        {
            _app.Store.Save(s);
            UpdateInfoText();
        }
    }

    private void UpdateInfoText()
    {
        var s = _app.Settings;
        InfoText.Text = $"当前生效：hwdec={s.EffectiveHwdec} · vo={s.Vo} · gpu-api=d3d11（{s.HwdecDisplay}）。\n设置即时保存并即时生效，无需“保存”按钮；解码出错会自动切换 CPU 软解并重试。";
    }

    // ───────────────────────── 更新 ─────────────────────────

    private static string Shorten(string text, int max)
    {
        text = (text ?? "").Trim();
        return text.Length <= max ? text : text[..max] + "…";
    }

    private void ApplyUpdateInfoToSettings()
    {
        if (_updateInfo is null) return;
        UpdateStatusText.Text = $"发现新版本 v{_updateInfo.VersionText}（当前 v{UpdateService.CurrentVersionText}）。";
        UpdateNotesText.Text = string.IsNullOrWhiteSpace(_updateInfo.Notes) ? "（无更新说明）" : Shorten(_updateInfo.Notes, 1500);
        NotesScroller.Visibility = Visibility.Visible;
        if (UpdateInstaller.IsSingleFileBuild) InstallUpdateBtn.Visibility = Visibility.Visible;
    }

    private async Task AutoCheckUpdateOnceAsync()
    {
        if (_settingsAutoChecked) return;
        _settingsAutoChecked = true;
        if (_updateInfo is not null) { ApplyUpdateInfoToSettings(); return; }
        await CheckUpdateAsync();
    }

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e) => await CheckUpdateAsync();

    private async Task CheckUpdateAsync()
    {
        if (_checkingUpdate || _installingUpdate) return;
        _checkingUpdate = true;
        CheckUpdateBtn.IsEnabled = false;
        InstallUpdateBtn.Visibility = Visibility.Collapsed;
        NotesScroller.Visibility = Visibility.Collapsed;
        UpdateStatusText.Text = "正在检查更新…";
        try
        {
            var info = await UpdateService.CheckLatestAsync();
            if (info is null)
            {
                _updateInfo = null;
                UpdateStatusText.Text = $"已是最新版本（v{UpdateService.CurrentVersionText}）。";
                return;
            }
            _updateInfo = info;
            UpdateStatusText.Text = $"发现新版本 v{info.VersionText}（当前 v{UpdateService.CurrentVersionText}）。";
            UpdateNotesText.Text = string.IsNullOrWhiteSpace(info.Notes) ? "（无更新说明）" : Shorten(info.Notes, 1500);
            NotesScroller.Visibility = Visibility.Visible;
            if (UpdateInstaller.IsSingleFileBuild)
            {
                InstallUpdateBtn.Visibility = Visibility.Visible;
            }
            else
            {
                UpdateStatusText.Text += "\n当前为目录版（便携文件夹），自动安装仅支持单文件 exe；请点“打开发布页面”下载新版压缩包。";
            }
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = "检查更新失败：" + ex.Message;
        }
        finally
        {
            _checkingUpdate = false;
            CheckUpdateBtn.IsEnabled = true;
        }
    }

    private void OpenRelease_Click(object sender, RoutedEventArgs e)
    {
        string url = _updateInfo?.ReleaseUrl ?? $"https://github.com/{UpdateService.Owner}/{UpdateService.Repo}/releases";
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { UpdateStatusText.Text = "无法打开发布页面：" + ex.Message; }
    }

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_updateInfo is null || _checkingUpdate || _installingUpdate) return;
        if (!UpdateInstaller.IsSingleFileBuild) return;
        _installingUpdate = true;
        CheckUpdateBtn.IsEnabled = false;
        InstallUpdateBtn.IsEnabled = false;
        try
        {
            string dir = Path.Combine(Path.GetTempPath(), "FntvWin-update");
            Directory.CreateDirectory(dir);
            string dest = Path.Combine(dir, $"FntvWin-{_updateInfo.VersionText}-win-x64.exe");
            if (File.Exists(dest)) File.Delete(dest);
            UpdateProgress.Visibility = Visibility.Visible;
            UpdateProgress.Value = 0;
            UpdateStatusText.Text = $"正在下载 v{_updateInfo.VersionText} … 0%";
            var prog = new Progress<double>(p =>
            {
                UpdateProgress.Value = p * 100;
                UpdateStatusText.Text = $"正在下载 v{_updateInfo.VersionText} … {p * 100:0}%";
            });
            await UpdateService.DownloadAsync(_updateInfo, dest, prog);
            UpdateProgress.Value = 100;
            UpdateStatusText.Text = "下载完成，正在校验 SHA256 与数字签名…";
            var (ok, msg) = UpdateService.VerifyUpdateFile(dest, _updateInfo);
            if (!ok)
            {
                UpdateStatusText.Text = "更新包校验失败：" + msg;
                return;
            }
            UpdateStatusText.Text = "校验通过，正在安装并重启…";
            UpdateInstaller.Launch(dest, _updateInfo.VersionText);
            await Task.Delay(400);
            SaveWindowState();
            _app.ExitApp();
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = "更新失败：" + ex.Message;
            UpdateProgress.Visibility = Visibility.Collapsed;
        }
        finally
        {
            _installingUpdate = false;
            InstallUpdateBtn.IsEnabled = true;
            CheckUpdateBtn.IsEnabled = true;
        }
    }
}
