using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FntvWin.Core;

public class FnException : Exception
{
    public FnException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class FnAuthException : FnException
{
    public FnAuthException(string message) : base(message) { }
}

/// <summary>
/// 飞牛影视（trim.media / mediasrv）HTTP API 客户端。
/// 已在 0.10.0（mediasrv 0.8.46）上实测：登录、媒体库、条目、play/info、stream、media/range、play/record。
/// </summary>
public sealed class FnApiClient : IDisposable
{
    public static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private bool _legacySignature;

    public string BaseUrl { get; }
    public string? Token { get; set; }
    public string? Username { get; private set; }
    public string Host => new Uri(BaseUrl).Host;

    public FnApiClient(string baseUrl, string? token = null, string? username = null, HttpClient? http = null)
    {
        if (string.IsNullOrWhiteSpace(baseUrl)) throw new ArgumentException("服务器地址不能为空", nameof(baseUrl));
        BaseUrl = baseUrl.Trim().TrimEnd('/');
        Token = token;
        Username = username;
        if (http is null)
        {
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            _ownsHttp = true;
        }
        else
        {
            _http = http;
        }
    }

    public void Dispose()
    {
        if (_ownsHttp) _http.Dispose();
    }

    private static string Serialize(object body) => JsonSerializer.Serialize(body, body.GetType(), JsonOpts);

    private async Task<FnResponse<T>> SendAsync<T>(HttpMethod method, string path,
        List<KeyValuePair<string, string>>? query, string? bodyJson, bool includeToken, CancellationToken ct)
    {
        Exception? last = null;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            string queryString = FnSigner.BuildQueryString(query);
            string authx = _legacySignature
                ? FnSigner.BuildLegacyAuthx(includeToken ? Token : null)
                : FnSigner.BuildAuthx(method.Method, path, queryString, bodyJson);
            string url = BaseUrl + path + (queryString.Length > 0 ? "?" + queryString : "");

            using var req = new HttpRequestMessage(method, url);
            req.Headers.TryAddWithoutValidation("authx", authx);
            req.Headers.TryAddWithoutValidation("Accept", "application/json");
            if (includeToken && !string.IsNullOrEmpty(Token))
                req.Headers.TryAddWithoutValidation("Authorization", Token);
            if (bodyJson is not null)
                req.Content = new StringContent(bodyJson, Encoding.UTF8, "application/json");

            try
            {
                using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                string text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

                if (resp.StatusCode == HttpStatusCode.Unauthorized || resp.StatusCode == HttpStatusCode.Forbidden)
                    throw new FnAuthException($"登录已失效，请重新登录（HTTP {(int)resp.StatusCode}）");

                FnResponse<T>? parsed = null;
                string? parseError = null;
                try { parsed = JsonSerializer.Deserialize<FnResponse<T>>(text, JsonOpts); }
                catch (Exception ex) { parseError = ex.Message; }
                if (parsed is null) throw new FnException($"服务器返回异常（HTTP {(int)resp.StatusCode}）{parseError}");

                if (parsed.Code == 5000 && parsed.Msg.Contains("invalid sign", StringComparison.OrdinalIgnoreCase) && attempt < 2)
                {
                    // 0.10 用前端双 apiKey 签名；旧版本可能是 MD5(nonce+timestamp+token)。失败后自动切换再试。
                    if (!_legacySignature) _legacySignature = true;
                    continue;
                }
                return parsed;
            }
            catch (FnException) { throw; }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new FnException("请求超时，请检查 NAS 网络连接");
            }
            catch (HttpRequestException ex)
            {
                last = ex;
                if (attempt == 2) break;
                await Task.Delay(300 * (attempt + 1), ct).ConfigureAwait(false);
            }
        }
        throw new FnException("无法连接飞牛影视服务器：" + (last?.Message ?? "未知错误"), last);
    }

    private Task<FnResponse<T>> GetAsync<T>(string path, CancellationToken ct = default)
        => SendAsync<T>(HttpMethod.Get, path, null, null, true, ct);

    private Task<FnResponse<T>> PostAsync<T>(string path, object body, CancellationToken ct = default)
        => SendAsync<T>(HttpMethod.Post, path, null, Serialize(body), true, ct);

    public async Task<FnResponse<LoginData>> LoginAsync(string username, string password, CancellationToken ct = default)
    {
        _legacySignature = false;
        var req = new LoginRequest
        {
            Username = username,
            Password = FnSigner.Sha256Hex(password),
            AppName = "trimemedia-web",
        };
        var resp = await SendAsync<LoginData>(HttpMethod.Post, "/v/api/v2/user/loginByPassword", null,
            Serialize(req), includeToken: false, ct).ConfigureAwait(false);
        if (resp.IsSuccess && !string.IsNullOrEmpty(resp.Data?.Token))
        {
            Token = resp.Data!.Token;
            Username = username;
            _legacySignature = false;
        }
        return resp;
    }

    public Task<FnResponse<List<MediaDb>>> GetMediaDbsAsync(CancellationToken ct = default)
        => GetAsync<List<MediaDb>>("/v/api/v1/mediadb/list", ct);

    public Task<FnResponse<ItemListData>> GetItemsAsync(string ancestorGuid, int page, int pageSize,
        string sortColumn = "release_date", string sortType = "DESC", string[]? types = null, CancellationToken ct = default)
    {
        var body = new ItemListRequest
        {
            AncestorGuid = ancestorGuid,
            Page = page,
            PageSize = pageSize,
            SortColumn = sortColumn,
            SortType = sortType,
            Tags = types is { Length: > 0 } ? new ItemTags { Type = types.ToList() } : null,
        };
        return PostAsync<ItemListData>("/v/api/v1/item/list", body, ct);
    }

    public Task<FnResponse<MediaItem>> GetItemAsync(string guid, CancellationToken ct = default)
        => GetAsync<MediaItem>("/v/api/v1/item/" + Uri.EscapeDataString(guid), ct);

    public Task<FnResponse<List<MediaItem>>> GetSeasonsAsync(string tvGuid, CancellationToken ct = default)
        => GetAsync<List<MediaItem>>("/v/api/v1/season/list/" + Uri.EscapeDataString(tvGuid), ct);

    public Task<FnResponse<List<MediaItem>>> GetEpisodesAsync(string seasonGuid, CancellationToken ct = default)
        => GetAsync<List<MediaItem>>("/v/api/v1/episode/list/" + Uri.EscapeDataString(seasonGuid), ct);

    public Task<FnResponse<PlayInfoData>> GetPlayInfoAsync(string itemGuid, CancellationToken ct = default)
        => PostAsync<PlayInfoData>("/v/api/v1/play/info", new { item_guid = itemGuid }, ct);

    public Task<FnResponse<StreamListData>> GetStreamListAsync(string itemGuid, CancellationToken ct = default)
        => GetAsync<StreamListData>("/v/api/v1/stream/list/" + Uri.EscapeDataString(itemGuid), ct);

    /// <summary>全局搜索：GET /v/api/v1/search/list?q=关键词（服务端一次返回全部匹配，含 Person 类型）。</summary>
    public Task<FnResponse<List<MediaItem>>> SearchAsync(string keyword, CancellationToken ct = default)
    {
        var query = new List<KeyValuePair<string, string>>
        {
            new("q", keyword),
            new("page", "1"),
            new("page_size", "100"),
        };
        return SendAsync<List<MediaItem>>(HttpMethod.Get, "/v/api/v1/search/list", query, null, true, ct);
    }

    public Task<FnResponse<StreamResponseData>> GetStreamAsync(string mediaGuid, CancellationToken ct = default)
    {
        var body = new StreamRequest
        {
            MediaGuid = mediaGuid,
            Ip = FnSigner.Md5Hex(Username ?? ""),
            Header = new StreamRequestHeader { UserAgent = new List<string> { "trim_player" } },
            Level = 1,
        };
        return PostAsync<StreamResponseData>("/v/api/v1/stream", body, ct);
    }

    public Task<FnResponse<bool>> RecordPlayAsync(PlayRecordRequest req, CancellationToken ct = default)
        => PostAsync<bool>("/v/api/v1/play/record", req, ct);

    public Task<FnResponse<List<ContinueWatchingItem>>> GetContinueWatchingAsync(CancellationToken ct = default)
        => GetAsync<List<ContinueWatchingItem>>("/v/api/v1/play/list", ct);

    public Task<FnResponse<ServerInfoData>> GetServerInfoAsync(CancellationToken ct = default)
        => GetAsync<ServerInfoData>("/v/api/v1/server/info", ct);

    /// <summary>
    /// 选源：云盘/STRM 用 direct_link_qualities；本地文件用 media/range 原画流（NAS 只读文件，不转码）。
    /// </summary>
    public PlaySource ResolvePlaySource(PlayInfoData pi, StreamResponseData sd, string? mediaGuidOverride = null)
    {
        string mediaGuid = string.IsNullOrWhiteSpace(mediaGuidOverride) ? pi.MediaGuid : mediaGuidOverride!;
        if (sd.CloudStorageInfo is not null && sd.DirectLinkQualities.Count > 0
            && !string.IsNullOrWhiteSpace(sd.DirectLinkQualities[0].Url))
        {
            var headers = new List<string>();
            var cookie = sd.Header?.Cookie is { Count: > 0 } ck ? string.Join("; ", ck) : null;
            if (!string.IsNullOrWhiteSpace(cookie)) headers.Add("Cookie:" + cookie);
            var ua = sd.Header?.UserAgent is { Count: > 0 } uaList ? uaList[0] : null;
            headers.Add("User-Agent:" + (string.IsNullOrWhiteSpace(ua) ? "trim_player" : ua));
            return new PlaySource
            {
                Url = sd.DirectLinkQualities[0].Url,
                HeaderFields = headers,
                IsCloudDirect = true,
                MediaGuid = mediaGuid,
            };
        }

        var h = new List<string>
        {
            "Authorization:" + (Token ?? ""),
            "User-Agent:trim_player",
            "Accept-Encoding:identity",
        };
        return new PlaySource
        {
            Url = $"{BaseUrl}/v/api/v1/media/range/{mediaGuid}",
            HeaderFields = h,
            IsCloudDirect = false,
            MediaGuid = mediaGuid,
        };
    }

    public async Task<byte[]?> GetImageAsync(string? posterPath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(posterPath)) return null;
        string url = posterPath.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? posterPath
            : BaseUrl + "/v/api/v1/sys/img" + posterPath.Replace(" ", "%20");
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrEmpty(Token)) req.Headers.TryAddWithoutValidation("Authorization", Token);
        req.Headers.TryAddWithoutValidation("Accept", "image/webp,image/*,*/*");
        try
        {
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            return await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }
}
