using System.IO;
using System.Threading;
using System.Windows;
using FntvWin.Core;
using Microsoft.Win32;

namespace FntvWin.App;

public partial class App : Application
{
    private static readonly string CrashLog = Path.Combine(Path.GetTempPath(), "FntvWin-crash.log");
    private const string MutexName = @"Local\FntvWin.SingleInstance";
    private const string ShowEventName = @"Local\FntvWin.ShowWindow";

    private Mutex? _mutex;
    private bool _ownsMutex;
    private EventWaitHandle? _showEvent;
    private volatile bool _listening;

    public SettingsStore Store { get; private set; } = null!;
    public AppSettings Settings { get; set; } = null!;
    public FnApiClient? Api { get; set; }
    public PendingProgressStore Pending { get; private set; } = null!;
    /// <summary>测试入口：--autoplay &lt;itemGuid&gt; 启动后自动打开播放窗口。</summary>
    public string? AutoPlayItemGuid { get; set; }
    /// <summary>true 时主窗口 Closing 不再拦截（退出应用/切换账号/认证失效）。</summary>
    public bool IsExiting { get; private set; }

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
            // 单实例：再次启动 → 通知已有实例显示主窗口并退出
            _mutex = new Mutex(true, MutexName, out bool createdNew);
            _ownsMutex = createdNew;
            if (!createdNew)
            {
                try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
                Shutdown(0);
                return;
            }
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            StartShowListener();

            base.OnStartup(e);
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            Store = new SettingsStore();
            Settings = Store.Load();
            Settings.NormalizeTheme();
            Store.Save(Settings); // 持久化归一化后的主题字段（迁移旧版 theme 字段）
            Pending = new PendingProgressStore(Store.PendingProgressPath);
            ThemeManager.ApplyFromSettings(Settings);
            try { SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged; } catch { }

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
            ExitApp(1);
        }
    }

    private void StartShowListener()
    {
        _listening = true;
        var t = new Thread(() =>
        {
            while (_listening)
            {
                try
                {
                    if (!_showEvent!.WaitOne(400)) continue;
                }
                catch { break; }
                Dispatcher.BeginInvoke(new Action(ShowOrActivate));
            }
        })
        { IsBackground = true, Name = "FntvWin-ShowListener" };
        t.Start();
    }

    /// <summary>显示并激活已有窗口（单实例唤起）。</summary>
    public void ShowOrActivate()
    {
        try
        {
            if (MainWindow is Window w && w.IsLoaded)
            {
                if (!w.IsVisible) w.Show();
                if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
                w.Activate();
                w.Topmost = true;
                w.Topmost = false;
                w.Focus();
            }
        }
        catch { }
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.Desktop)) return;
        if ((Settings?.ThemeMode ?? "system") != "system") return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                ThemeManager.ApplyFromSettings(Settings!);
                (MainWindow as MainWindow)?.OnSystemThemeChanged();
            }
            catch { }
        }));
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

    /// <summary>真正退出应用（跳过“关闭即隐藏”拦截）。</summary>
    public void ExitApp(int code = 0)
    {
        IsExiting = true;
        Shutdown(code);
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        IsExiting = true;
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _listening = false;
        try { SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; } catch { }
        try { _showEvent?.Set(); } catch { }
        try { _showEvent?.Dispose(); } catch { }
        if (_ownsMutex) { try { _mutex?.ReleaseMutex(); } catch { } }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
