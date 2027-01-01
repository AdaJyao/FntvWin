using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace FntvWin.Core;

/// <summary>
/// 飞牛影视 0.10.0 Web 端的 Authx 签名算法（基于前端 JS 还原并实测通过）。
/// sign = MD5(apiKey + "_" + path + "_" + nonce + "_" + timestamp + "_" + MD5(body或排序后的query) + "_" + appKey)
/// 另有旧版文档算法 MD5(nonce+timestamp+token) 作为兼容回退。
/// </summary>
public static class FnSigner
{
    public const string ApiKey = "NDzZTVxnRKP8Z0jXg1VAMonaG8akvh";
    public const string AppKey = "16CCEB3D-AB42-077D-36A1-F355324E4237";

    public static string Md5Hex(string text) =>
        Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    public static string Sha256Hex(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    /// <summary>按 key 排序拼接 query（与前端 URLSearchParams 排序一致，空格用 %20）。</summary>
    public static string BuildQueryString(IEnumerable<KeyValuePair<string, string>>? pairs)
    {
        if (pairs is null) return "";
        return string.Join("&", pairs
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(p.Value)));
    }

    public static string BuildAuthx(string method, string path, string queryString, string? bodyJson,
        string? nonce = null, long? timestampMs = null)
    {
        string dataPart;
        if (string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase))
        {
            try { dataPart = Uri.UnescapeDataString(queryString ?? ""); }
            catch { dataPart = queryString ?? ""; }
        }
        else
        {
            dataPart = bodyJson ?? "";
        }

        string n = nonce ?? Random.Shared.Next(100000, 1000000).ToString(CultureInfo.InvariantCulture);
        string ts = (timestampMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).ToString(CultureInfo.InvariantCulture);
        string raw = string.Join("_", ApiKey, path, n, ts, Md5Hex(dataPart), AppKey);
        return $"nonce={n}&timestamp={ts}&sign={Md5Hex(raw)}";
    }

    /// <summary>社区文档（0.9.x）描述的旧算法：sign = MD5(nonce + timestamp + token)。</summary>
    public static string BuildLegacyAuthx(string? token, string? nonce = null, long? timestampMs = null)
    {
        string n = nonce ?? Random.Shared.Next(100000, 1000000).ToString(CultureInfo.InvariantCulture);
        string ts = (timestampMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).ToString(CultureInfo.InvariantCulture);
        return $"nonce={n}&timestamp={ts}&sign={Md5Hex(n + ts + (token ?? ""))}";
    }
}
