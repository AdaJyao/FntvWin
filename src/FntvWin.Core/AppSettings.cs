using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FntvWin.Core;

public sealed class AppSettings
{
    public string ServerUrl { get; set; } = "http://192.168.31.97:8005";
    public string Username { get; set; } = "";
    /// <summary>auto = 自动；gpu = 指定 GPU 硬解；cpu = CPU 软解。</summary>
    public string HwdecMode { get; set; } = "auto";
    public string HwdecGpu { get; set; } = "d3d11va";
    public string Vo { get; set; } = "gpu-next";
    public int CacheMb { get; set; } = 768;
    public string PreferredGpu { get; set; } = "";
    public int Volume { get; set; } = 100;
    /// <summary>主题模式：system（跟随系统）/ dark（深色）/ light（浅色）。</summary>
    public string ThemeMode { get; set; } = "system";
    /// <summary>深色模式使用的 BatteryHub 色板 id（默认 onyx）。</summary>
    public string ThemeDark { get; set; } = "onyx";
    /// <summary>浅色模式使用的 BatteryHub 色板 id（默认 pearl）。</summary>
    public string ThemeLight { get; set; } = "pearl";
    /// <summary>旧版主题字段（仅用于迁移，迁移后清空）。</summary>
    public string Theme { get; set; } = "";

    // 主窗口位置/大小记忆（BatteryHub 约定），int.MinValue 表示未记录
    public int MainWinX { get; set; } = int.MinValue;
    public int MainWinY { get; set; } = int.MinValue;
    public int MainWinW { get; set; } = 0;
    public int MainWinH { get; set; } = 0;
    public bool MainWinMax { get; set; }

    /// <summary>把旧版主题 id 迁移到 BatteryHub 色板 + 主题模式。</summary>
    public void NormalizeTheme()
    {
        string legacy = (Theme ?? "").Trim().ToLowerInvariant();
        if (legacy.Length > 0)
        {
            switch (legacy)
            {
                case "midnight": ThemeDark = "onyx"; ThemeMode = "dark"; break;
                case "obsidian": ThemeDark = "graphite"; ThemeMode = "dark"; break;
                case "mocha": ThemeDark = "umber"; ThemeMode = "dark"; break;
                case "aurora": ThemeDark = "aurora"; ThemeMode = "dark"; break;
                case "light": ThemeLight = "pearl"; ThemeMode = "light"; break;
                default:
                    if (legacy is "onyx" or "umber" or "graphite" or "ocean" or "slate" or "pine" or "neon" or "plum" or "ember" or "sunset" or "volt" or "gray" or "blackvanilla")
                    { ThemeDark = legacy; ThemeMode = "dark"; }
                    else if (legacy is "pearl" or "linen" or "sage" or "lilac" or "snow" or "vanilla" or "sakura" or "lagoon" or "apricot" or "matcha" or "glacier" or "cherry" or "prism" or "silver")
                    { ThemeLight = legacy; ThemeMode = "light"; }
                    break;
            }
            Theme = "";
        }
        if (ThemeMode is not ("system" or "dark" or "light")) ThemeMode = "system";
        if (string.IsNullOrWhiteSpace(ThemeDark)) ThemeDark = "onyx";
        if (string.IsNullOrWhiteSpace(ThemeLight)) ThemeLight = "pearl";
    }

    public string EffectiveHwdec => HwdecMode switch
    {
        "cpu" => "no",
        "gpu" => string.IsNullOrWhiteSpace(HwdecGpu) ? "d3d11va" : HwdecGpu,
        _ => "auto-safe",
    };

    public string HwdecDisplay => HwdecMode switch
    {
        "cpu" => "CPU 软解 (hwdec=no)",
        "gpu" => $"GPU 指定 (hwdec={EffectiveHwdec})",
        _ => "自动 (hwdec=auto-safe)",
    };
}

/// <summary>
/// 设置与令牌持久化：默认 %LOCALAPPDATA%\FntvWin（不可写时依次回退 %APPDATA%、%TEMP%）；
/// 环境变量 FNTV_DATA_DIR 可覆盖；exe 同目录存在 portable.flag 时优先使用 &lt;exe目录&gt;\data（便携模式）。
/// token 用 DPAPI(CurrentUser) 加密。
/// </summary>
public sealed class SettingsStore
{
    public string Dir { get; }
    public string SettingsPath => Path.Combine(Dir, "settings.json");
    public string TokenPath => Path.Combine(Dir, "token.dat");
    public string PendingProgressPath => Path.Combine(Dir, "pending-progress.json");
    public string? LastError { get; private set; }

    private static readonly JsonSerializerOptions Opts = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public SettingsStore(string? dir = null)
    {
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Dir = dir;
            Directory.CreateDirectory(Dir);
            return;
        }

        var candidates = new List<string>();
        // 1) 环境变量覆盖（测试/便携） 2) 便携模式（exe 同目录 portable.flag → data\）
        string envDir = Environment.GetEnvironmentVariable("FNTV_DATA_DIR") ?? "";
        if (!string.IsNullOrWhiteSpace(envDir)) candidates.Add(envDir);
        // 单文件发布时 AppContext.BaseDirectory 指向运行时解压目录；便携标志应看 exe 实际所在目录
        string exeDir = Path.GetDirectoryName(Environment.ProcessPath ?? "") ?? "";
        if (exeDir.Length == 0) exeDir = AppContext.BaseDirectory;
        if (File.Exists(Path.Combine(exeDir, "portable.flag")))
            candidates.Add(Path.Combine(exeDir, "data"));
        // 3) %LOCALAPPDATA%\FntvWin → 4) %APPDATA%\FntvWin → 5) %TEMP%\FntvWin
        string lad = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(lad)) candidates.Add(Path.Combine(lad, "FntvWin"));
        string envLad = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "";
        if (!string.IsNullOrWhiteSpace(envLad)) candidates.Add(Path.Combine(envLad, "FntvWin"));
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrWhiteSpace(roaming)) candidates.Add(Path.Combine(roaming, "FntvWin"));
        candidates.Add(Path.Combine(Path.GetTempPath(), "FntvWin"));

        string chosen = "";
        Exception? last = null;
        foreach (string c in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                Directory.CreateDirectory(c);
                string probe = Path.Combine(c, ".write-test-" + Environment.ProcessId);
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                chosen = c;
                break;
            }
            catch (Exception ex) { last = ex; }
        }
        if (string.IsNullOrEmpty(chosen)) throw new IOException("无法创建可写的数据目录", last);
        Dir = chosen;
    }

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath), Opts) ?? new AppSettings();
                s.NormalizeTheme();
                return s;
            }
        }
        catch { }
        var fresh = new AppSettings();
        fresh.NormalizeTheme();
        return fresh;
    }

    public void Save(AppSettings s)
    {
        try
        {
            // 原子写：先写临时文件再替换，避免进程中断留下半截 JSON
            string tmp = SettingsPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(s, Opts));
            File.Move(tmp, SettingsPath, true);
            LastError = null;
        }
        catch (Exception ex) { LastError = "保存设置失败：" + ex.Message; }
    }

    public string? LoadToken()
    {
        try
        {
            if (!File.Exists(TokenPath)) return null;
            var bytes = ProtectedData.Unprotect(File.ReadAllBytes(TokenPath), null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
        catch { return null; }
    }

    public void SaveToken(string? token)
    {
        try
        {
            if (string.IsNullOrEmpty(token))
            {
                if (File.Exists(TokenPath)) File.Delete(TokenPath);
                return;
            }
            File.WriteAllBytes(TokenPath, ProtectedData.Protect(Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser));
            LastError = null;
        }
        catch (Exception ex) { LastError = "保存令牌失败：" + ex.Message; }
    }
}
