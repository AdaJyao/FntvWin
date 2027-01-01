using System.Windows;
using System.Windows.Controls;
using FntvWin.Core;

namespace FntvWin.App;

public partial class SettingsWindow : Window
{
    private readonly App _app = (App)Application.Current;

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
