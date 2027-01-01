using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace FntvWin.Core;

/// <summary>GitHub 最新 Release 的信息（FntvWin 自动更新）。</summary>
public sealed record UpdateInfo(
    Version Version,
    string Tag,
    string Name,
    string Notes,
    string ReleaseUrl,
    string AssetName,
    string AssetUrl,
    long AssetSize,
    string Sha256)
{
    public string VersionText => $"{Version.Major}.{Version.Minor}.{Version.Build}";
}

/// <summary>检查 / 下载 / 校验 GitHub 上 FntvWin 的最新版本。</summary>
public static class UpdateService
{
    public const string Owner = "AdaJyao";
    public const string Repo = "FntvWin";
    /// <summary>发布用代码签名证书（CN=AdaJyao）的 SHA1 指纹；更新包必须由此证书签名。</summary>
    public const string SignerThumbprint = "02CEB09167769BD7DD26FEE7F915D8B48DAF7ECC";
    /// <summary>更新清单：随每个 Release 上传，固定在最新 Release 的资产里，不消耗 API 配额。</summary>
    public const string ManifestAsset = "update.json";

    public static Version CurrentVersion
    {
        get
        {
            var v = Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    public static string CurrentVersionText => Format(CurrentVersion);

    public static string Format(Version v) => $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";

    private static HttpClient CreateClient(TimeSpan timeout)
    {
        var http = new HttpClient { Timeout = timeout };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("FntvWin-Updater/1.0");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return http;
    }

    private static string Str(JsonElement e, string name)
        => e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() ?? "" : "";

    /// <summary>查询最新 Release；没有比当前版本更新的版本时返回 null。</summary>
    public static async Task<UpdateInfo?> CheckLatestAsync(CancellationToken ct = default)
    {
        UpdateInfo? info = null;
        try { info = await CheckViaManifestAsync(ct).ConfigureAwait(false); }
        catch { info = null; }
        if (info is null)
        {
            try { info = await CheckViaApiAsync(ct).ConfigureAwait(false); }
            catch { info = null; }
        }
        if (info is null || info.Version <= CurrentVersion) return null;
        return info;
    }

    /// <summary>主通道：https://github.com/AdaJyao/FntvWin/releases/latest/download/update.json（无 API 限流）。</summary>
    private static async Task<UpdateInfo?> CheckViaManifestAsync(CancellationToken ct)
    {
        using var http = CreateClient(TimeSpan.FromSeconds(15));
        string url = $"https://github.com/{Owner}/{Repo}/releases/latest/download/{ManifestAsset}";
        string json = await http.GetStringAsync(url, ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string verText = Str(root, "version").TrimStart('v', 'V', ' ');
        if (!Version.TryParse(verText, out var latest)) return null;
        latest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));
        string vText = Format(latest);
        string tag = Str(root, "tag");
        if (tag.Length == 0) tag = "v" + vText;
        string exe = Str(root, "exe_url");
        if (exe.Length == 0) exe = $"https://github.com/{Owner}/{Repo}/releases/download/{tag}/FntvWin-{vText}-win-x64.exe";
        string name = Path.GetFileName(new Uri(exe).AbsolutePath);
        if (string.IsNullOrEmpty(name)) name = $"FntvWin-{vText}-win-x64.exe";
        long size = 0;
        if (root.TryGetProperty("size", out var se) && se.TryGetInt64(out long s)) size = s;
        string sha = Str(root, "sha256");
        if (sha.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) sha = sha[7..].Trim();
        string releaseUrl = Str(root, "release_url");
        if (releaseUrl.Length == 0) releaseUrl = $"https://github.com/{Owner}/{Repo}/releases/tag/{tag}";
        string notes = Str(root, "notes");
        string title = Str(root, "name");
        if (title.Length == 0) title = tag;
        return new UpdateInfo(latest, tag, title, notes, releaseUrl, name, exe, size, sha);
    }

    /// <summary>回退通道：GitHub API releases/latest（未认证 60 次/小时，可能被限流）。</summary>
    private static async Task<UpdateInfo?> CheckViaApiAsync(CancellationToken ct)
    {
        using var http = CreateClient(TimeSpan.FromSeconds(15));
        string json = await http.GetStringAsync($"https://api.github.com/repos/{Owner}/{Repo}/releases/latest", ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string tag = Str(root, "tag_name");
        string ver = tag.TrimStart('v', 'V', ' ');
        if (!Version.TryParse(ver, out var latest)) return null;
        latest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));

        string verText = Format(latest);
        string? assetName = null, assetUrl = null, sha = "";
        long size = 0;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            JsonElement? chosen = null;
            foreach (var asset in assets.EnumerateArray())
            {
                string n = Str(asset, "name");
                if (string.Equals(n, $"FntvWin-{verText}-win-x64.exe", StringComparison.OrdinalIgnoreCase)) { chosen = asset; break; }
                if (chosen is null && n.EndsWith("-win-x64.exe", StringComparison.OrdinalIgnoreCase)) chosen = asset;
            }
            if (chosen is JsonElement chosenAsset)
            {
                assetName = Str(chosenAsset, "name");
                assetUrl = Str(chosenAsset, "browser_download_url");
                if (chosenAsset.TryGetProperty("size", out var se) && se.TryGetInt64(out long s)) size = s;
                string d = Str(chosenAsset, "digest");
                if (d.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) sha = d[7..].Trim();
            }
        }
        if (string.IsNullOrEmpty(assetName) || string.IsNullOrEmpty(assetUrl)) return null;

        return new UpdateInfo(
            latest,
            tag,
            Str(root, "name"),
            Str(root, "body"),
            Str(root, "html_url") is { Length: > 0 } hu ? hu : $"https://github.com/{Owner}/{Repo}/releases",
            assetName, assetUrl!, size, sha);
    }

    /// <summary>下载更新 exe 到指定路径，并报告 0–1 进度。</summary>
    public static async Task DownloadAsync(UpdateInfo info, string destPath, IProgress<double>? progress, CancellationToken ct = default)
    {
        using var http = CreateClient(Timeout.InfiniteTimeSpan);
        using var resp = await http.GetAsync(info.AssetUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        long total = resp.Content.Headers.ContentLength ?? info.AssetSize;
        await using var fs = File.Create(destPath);
        await using var s = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var buf = new byte[81920];
        long read = 0;
        int n;
        while ((n = await s.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
        {
            await fs.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
            read += n;
            if (total > 0) progress?.Report(Math.Clamp((double)read / total, 0, 1));
        }
        if (total > 0 && read != total) throw new IOException($"下载不完整：{read}/{total} 字节");
    }

    /// <summary>校验 SHA256（如有）与签名证书指纹（必须为 FntvWin 发布证书）。</summary>
    public static (bool Ok, string Message) VerifyUpdateFile(string path, UpdateInfo info)
    {
        if (!string.IsNullOrEmpty(info.Sha256))
        {
            using var stream = File.OpenRead(path);
            string actual = Convert.ToHexString(SHA256.HashData(stream));
            if (!string.Equals(actual, info.Sha256, StringComparison.OrdinalIgnoreCase))
                return (false, $"SHA256 不匹配（实际 {actual[..16]}…）");
        }
        try
        {
            var cert = X509Certificate.CreateFromSignedFile(path);
            string tp = cert.GetCertHashString();
            if (!string.Equals(tp, SignerThumbprint, StringComparison.OrdinalIgnoreCase))
                return (false, $"签名证书不匹配（{tp}）");
        }
        catch
        {
            return (false, "文件未签名或签名无效");
        }
        return (true, "校验通过");
    }
}
