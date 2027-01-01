using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using FntvWin.Core;

namespace FntvWin.App;

public partial class SettingsWindow : Window
{
    private readonly App _app = (App)Application.Current;
    private UpdateInfo? _update;
    private bool _checking, _installing, _autoChecked;

    public SettingsWindow()
    {
        InitializeComponent();
        WindowChrome.Attach(this);
        var s = _app.Settings;

        ThemeCombo.ItemsSource = ThemeManager.Themes.Select(t => t.Name + (t.Dark ? " · 深色" : " · 浅色")).ToList();
        int ti = Array.FindIndex(ThemeManager.Themes, t => string.Equals(t.Id, s.Theme, StringComparison.OrdinalIgnoreCase));
        ThemeCombo.SelectedIndex = ti >= 0 ? ti : 0;

        ModeCombo.SelectedIndex = s.HwdecMode switch { "gpu" => 1, "cpu" => 2, _ => 0 };
        GpuCombo.SelectedIndex = Math.Max(0, Array.FindIndex(new[] { "d3d11va", "nvdec", "qsv", "dxva2" }, x => string.Equals(x, s.HwdecGpu, StringComparison.OrdinalIgnoreCase)));
        VoCombo.SelectedIndex = string.Equals(s.Vo, "gpu", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        GpuAdapterBox.Text = s.PreferredGpu;
        CacheBox.Text = s.CacheMb.ToString();
        VolumeBox.Text = s.Volume.ToString();

        ModeCombo.SelectionChanged += (_, _) => UpdateInfo();
        GpuCombo.SelectionChanged += (_, _) => UpdateInfo();
        VoCombo.SelectionChanged += (_, _) => UpdateInfo();
        UpdateInfo();

        VersionText.Text = $"当前版本 v{UpdateService.CurrentVersionText}";
        Loaded += async (_, _) =>
        {
            if (_autoChecked) return;
            _autoChecked = true;
            await CheckUpdateAsync();
        };
    }

    // ───────────────────────── 更新 ─────────────────────────

    private static string Shorten(string text, int max)
    {
        text = (text ?? "").Trim();
        return text.Length <= max ? text : text[..max] + "…";
    }

    private async Task CheckUpdateAsync()
    {
        if (_checking || _installing) return;
        _checking = true;
        CheckUpdateBtn.IsEnabled = false;
        InstallUpdateBtn.Visibility = Visibility.Collapsed;
        NotesScroller.Visibility = Visibility.Collapsed;
        UpdateStatusText.Text = "正在检查更新…";
        try
        {
            var info = await UpdateService.CheckLatestAsync();
            if (info is null)
            {
                _update = null;
                UpdateStatusText.Text = $"已是最新版本（v{UpdateService.CurrentVersionText}）。";
                return;
            }
            _update = info;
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
            _checking = false;
            CheckUpdateBtn.IsEnabled = true;
        }
    }

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e) => await CheckUpdateAsync();

    private void OpenRelease_Click(object sender, RoutedEventArgs e)
    {
        string url = _update?.ReleaseUrl ?? $"https://github.com/{UpdateService.Owner}/{UpdateService.Repo}/releases";
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { UpdateStatusText.Text = "无法打开发布页面：" + ex.Message; }
    }

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_update is null || _checking || _installing) return;
        if (!UpdateInstaller.IsSingleFileBuild) return;
        _installing = true;
        CheckUpdateBtn.IsEnabled = false;
        InstallUpdateBtn.IsEnabled = false;
        try
        {
            string dir = Path.Combine(Path.GetTempPath(), "FntvWin-update");
            Directory.CreateDirectory(dir);
            string dest = Path.Combine(dir, $"FntvWin-{_update.VersionText}-win-x64.exe");
            if (File.Exists(dest)) File.Delete(dest);
            UpdateProgress.Visibility = Visibility.Visible;
            UpdateProgress.IsIndeterminate = false;
            UpdateProgress.Value = 0;
            UpdateStatusText.Text = $"正在下载 v{_update.VersionText} … 0%";
            var prog = new Progress<double>(p =>
            {
                UpdateProgress.Value = p * 100;
                UpdateStatusText.Text = $"正在下载 v{_update.VersionText} … {p * 100:0}%";
            });
            await UpdateService.DownloadAsync(_update, dest, prog);
            UpdateProgress.Value = 100;
            UpdateStatusText.Text = "下载完成，正在校验 SHA256 与数字签名…";
            var (ok, msg) = UpdateService.VerifyUpdateFile(dest, _update);
            if (!ok)
            {
                UpdateStatusText.Text = "更新包校验失败：" + msg;
                return;
            }
            UpdateStatusText.Text = "校验通过，正在安装并重启…";
            UpdateProgress.IsIndeterminate = true;
            UpdateInstaller.Launch(dest, _update.VersionText);
            await Task.Delay(400);
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = "更新失败：" + ex.Message;
            UpdateProgress.Visibility = Visibility.Collapsed;
        }
        finally
        {
            _installing = false;
            InstallUpdateBtn.IsEnabled = true;
            CheckUpdateBtn.IsEnabled = true;
        }
    }

    private static string HwdecOf(int mode, int gpu) => mode switch
    {
        2 => "no",
        1 => new[] { "d3d11va", "nvdec", "qsv", "dxva2" }[Math.Clamp(gpu, 0, 3)],
        _ => "auto-safe",
    };

    private static string VoOf(int index) => index == 1 ? "gpu" : "gpu-next";

    private void UpdateInfo()
    {
        string hw = HwdecOf(ModeCombo.SelectedIndex, GpuCombo.SelectedIndex);
        InfoText.Text = $"当前将生效：hwdec={hw} · vo={VoOf(VoCombo.SelectedIndex)} · gpu-api=d3d11。\n" +
                        "播放页右上角实时显示 hwdec-current / vo / codec / 丢帧数；解码出错会自动切 CPU 软解并从当前位置重试。";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(CacheBox.Text.Trim(), out int cache) || cache < 64 || cache > 4096) { ErrorText.Text = "缓存上限需为 64–4096 的整数"; return; }
        if (!int.TryParse(VolumeBox.Text.Trim(), out int vol) || vol < 0 || vol > 150) { ErrorText.Text = "默认音量需为 0–150 的整数"; return; }
        var s = _app.Settings;
        s.Theme = ThemeManager.Themes[Math.Clamp(ThemeCombo.SelectedIndex, 0, ThemeManager.Themes.Length - 1)].Id;
        s.HwdecMode = ModeCombo.SelectedIndex switch { 1 => "gpu", 2 => "cpu", _ => "auto" };
        s.HwdecGpu = new[] { "d3d11va", "nvdec", "qsv", "dxva2" }[Math.Clamp(GpuCombo.SelectedIndex, 0, 3)];
        s.Vo = VoOf(VoCombo.SelectedIndex);
        s.PreferredGpu = (GpuAdapterBox.Text ?? "").Trim();
        s.CacheMb = cache;
        s.Volume = vol;
        _app.Store.Save(s);
        ThemeManager.Apply(s.Theme); // 即时换肤（DynamicResource 自动刷新 + 标题栏）
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
