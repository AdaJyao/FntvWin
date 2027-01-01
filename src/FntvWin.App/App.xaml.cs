using System.IO;
using System.Windows;
using FntvWin.Core;

namespace FntvWin.App;

public partial class App : Application
{
    private static readonly string CrashLog = Path.Combine(Path.GetTempPath(), "FntvWin-crash.log");

    public SettingsStore Store { get; private set; } = null!;
    public AppSettings Settings { get; set; } = null!;
    public FnApiClient? Api { get; set; }
    public PendingProgressStore Pending { get; private set; } = null!;
    /// <summary>测试入口：--autoplay &lt;itemGuid&gt; 启动后自动打开播放窗口。</summary>
    public string? AutoPlayItemGuid { get; set; }

    public App()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash("AppDomain", e.ExceptionObject as Exception);
        DispatcherUnhandledException += (_, e) => { LogCrash("Dispatcher", e.Exception); e.Handled = true; };
        TaskScheduler.UnobservedTaskException += (_, e) => LogCrash("Task", e.Exception);
    }

    public static void LogCrash(string source, Exception? ex)
    {
        try { File.AppendAllText(CrashLog, $"[{DateTime.Now:HH:mm:ss}] [{source}] {ex}\n"); } catch { }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        try
        {
            base.OnStartup(e);
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            Store = new SettingsStore();
            Settings = Store.Load();
            Pending = new PendingProgressStore(Store.PendingProgressPath);
            ThemeManager.Apply(Settings.Theme);
            for (int i = 0; i + 1 < e.Args.Length; i++)
            {
                if (string.Equals(e.Args[i], "--autoplay", StringComparison.OrdinalIgnoreCase))
                    AutoPlayItemGuid = e.Args[i + 1];
            }

            string? token = Store.LoadToken();
            if (!string.IsNullOrEmpty(token) && !string.IsNullOrEmpty(Settings.Username) && !string.IsNullOrWhiteSpace(Settings.ServerUrl))
            {
                Api = new FnApiClient(Settings.ServerUrl, token, Settings.Username);
                ShowMain();
            }
            else
            {
                ShowLogin();
            }
        }
        catch (Exception ex)
        {
            LogCrash("OnStartup", ex);
            try { MessageBox.Show("启动失败：" + ex.Message, "飞牛影视", MessageBoxButton.OK, MessageBoxImage.Error); } catch { }
            Shutdown(1);
        }
    }

    public void ShowLogin()
    {
        var login = new LoginWindow();
        MainWindow = login;
        login.Show();
    }

    public void ShowMain()
    {
        var main = new MainWindow();
        MainWindow = main;
        main.Show();
    }
}
