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
    /// <summary>界面主题：midnight / obsidian / mocha / aurora / light。</summary>
    public string Theme { get; set; } = "midnight";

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
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath), Opts) ?? new AppSettings();
        }
        catch { }
        return new AppSettings();
    }

    public void Save(AppSettings s)
    {
        try { File.WriteAllText(SettingsPath, JsonSerializer.Serialize(s, Opts)); LastError = null; }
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
