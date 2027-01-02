using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace FntvWin.App;

/// <summary>窗口外观辅助：标题栏跟随主题（DWM 深/浅色）、无边框主窗口圆角（Win11）。</summary>
public static class WindowChrome
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private static readonly HashSet<Window> Rounded = new();

    public static void Attach(Window window, bool rounded = false)
    {
        if (rounded) Rounded.Add(window);
        if (window.IsLoaded) Set(window);
        else window.SourceInitialized += (_, _) => Set(window);
    }

    public static void RefreshAll()
    {
        try
        {
            foreach (Window w in Application.Current.Windows) Set(w);
        }
        catch { }
    }

    private static void Set(Window window)
    {
        try
        {
            IntPtr h = new WindowInteropHelper(window).Handle;
            if (h == IntPtr.Zero) return;
            int v = ThemeManager.IsDark ? 1 : 0;
            DwmSetWindowAttribute(h, 20, ref v, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
            DwmSetWindowAttribute(h, 19, ref v, sizeof(int)); // 旧版 Win10 兼容
            if (Rounded.Contains(window))
            {
                int pref = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(h, 33, ref pref, sizeof(int)); // DWMWA_WINDOW_CORNER_PREFERENCE（Win11）
            }
        }
        catch { }
    }
}
