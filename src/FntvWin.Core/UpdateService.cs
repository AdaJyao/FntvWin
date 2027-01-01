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

    /// <summary>查询最新 Release；没有比当前版本更新的版本时返回 null。</summary>
    public static async Task<UpdateInfo?> CheckLatestAsync(CancellationToken ct = default)
    {
        using var http = CreateClient(TimeSpan.FromSeconds(15));
        string json = await http.GetStringAsync($"https://api.github.com/repos/{Owner}/{Repo}/releases/latest", ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
        string ver = tag.TrimStart('v', 'V', ' ');
        if (!Version.TryParse(ver, out var latest)) return null;
        latest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));
        if (latest <= CurrentVersion) return null;

        string verText = Format(latest);
        string? assetName = null, assetUrl = null, sha = "";
        long size = 0;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            JsonElement? chosen = null;
            foreach (var asset in assets.EnumerateArray())
            {
                string n = asset.TryGetProperty("name", out var ne) ? ne.GetString() ?? "" : "";
                if (string.Equals(n, $"FntvWin-{verText}-win-x64.exe", StringComparison.OrdinalIgnoreCase)) { chosen = asset; break; }
                if (chosen is null && n.EndsWith("-win-x64.exe", StringComparison.OrdinalIgnoreCase)) chosen = asset;
            }
            if (chosen is JsonElement chosenAsset)
            {
                assetName = chosenAsset.TryGetProperty("name", out var ne2) ? ne2.GetString() : null;
                assetUrl = chosenAsset.TryGetProperty("browser_download_url", out var ue) ? ue.GetString() : null;
                if (chosenAsset.TryGetProperty("size", out var se) && se.TryGetInt64(out long s)) size = s;
                if (chosenAsset.TryGetProperty("digest", out var de) && de.ValueKind == JsonValueKind.String)
                {
                    string d = de.GetString() ?? "";
                    if (d.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) sha = d[7..].Trim();
                }
            }
        }
        if (string.IsNullOrEmpty(assetName) || string.IsNullOrEmpty(assetUrl)) return null;

        return new UpdateInfo(
            latest,
            tag,
            root.TryGetProperty("name", out var nameE) ? nameE.GetString() ?? "" : "",
            root.TryGetProperty("body", out var bodyE) ? bodyE.GetString() ?? "" : "",
            root.TryGetProperty("html_url", out var htmlE) ? htmlE.GetString() ?? "" : $"https://github.com/{Owner}/{Repo}/releases",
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
