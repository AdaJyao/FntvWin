using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace FntvWin.App;

/// <summary>让窗口标题栏跟随主题（深色/浅色）。</summary>
public static class WindowChrome
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static void Attach(Window window)
    {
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
        }
        catch { }
    }
}
