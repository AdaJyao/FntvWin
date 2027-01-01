using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using FntvWin.Core;
using FntvWin.Player;

namespace FntvProbe;

internal static class Program
{
    private static string _baseUrl = "http://192.168.31.97:8005";
    private static string _user = "";
    private static string _pass = "";
    private static string _itemGuid = "17c138c558a24815aa83d01160f3c215";
    private static int _seconds = 14;
    private static bool _writeProgress;
    private static long? _setTs;
    private static string _query = "";

    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        var positional = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--base": _baseUrl = args[++i]; break;
                case "--user": _user = args[++i]; break;
                case "--pass": _pass = args[++i]; break;
                case "--item": _itemGuid = args[++i]; break;
                case "--seconds": _seconds = int.Parse(args[++i]); break;
                case "--write-progress": _writeProgress = true; break;
                case "--set-ts": _setTs = long.Parse(args[++i]); break;
                case "--query": _query = args[++i]; break;
                default: positional.Add(args[i]); break;
            }
        }
        string mode = positional.Count > 0 ? positional[0] : "core";
        try
        {
            return mode switch
            {
                "player" => RunPlayerAsync().GetAwaiter().GetResult(),
                "seed" => RunSeedAsync().GetAwaiter().GetResult(),
                "tv" => RunTvAsync().GetAwaiter().GetResult(),
                _ => RunCoreAsync().GetAwaiter().GetResult(),
            };
        }
        catch (Exception ex)
        {
            Console.WriteLine("FATAL: " + ex);
            return 2;
        }
    }

    private static async Task<(FnApiClient api, PlayInfoData pi, StreamResponseData sd, PlaySource src)> ConnectAsync(bool playTest = false)
    {
        if (string.IsNullOrEmpty(_user) || string.IsNullOrEmpty(_pass)) throw new ArgumentException("需要 --user 与 --pass");
        var api = new FnApiClient(_baseUrl);
        var login = await api.LoginAsync(_user, _pass);
        if (!login.IsSuccess) throw new InvalidOperationException("登录失败：" + login.Msg);
        Console.WriteLine($"login ok tokenLen={api.Token?.Length}");
        var piResp = await api.GetPlayInfoAsync(_itemGuid);
        if (!piResp.IsSuccess || piResp.Data is null) throw new InvalidOperationException("play/info 失败：" + piResp.Msg);
        var pi = piResp.Data;
        var sdResp = await api.GetStreamAsync(pi.MediaGuid);
        if (!sdResp.IsSuccess || sdResp.Data is null) throw new InvalidOperationException("stream 失败：" + sdResp.Msg);
        var sd = sdResp.Data;
        var src = api.ResolvePlaySource(pi, sd);
        if (playTest) Console.Title = "FntvProbe · " + (pi.Item?.Title ?? "");
        return (api, pi, sd, src);
    }

    /// <summary>开发用：登录并写入本机设置/DPAPI 令牌，让 GUI 直接进入主界面（不经过密码输入）。</summary>
    private static async Task<int> RunSeedAsync()
    {
        var store = new SettingsStore();
        var settings = store.Load();
        settings.ServerUrl = _baseUrl;
        settings.Username = _user;
        using var api = new FnApiClient(_baseUrl);
        var login = await api.LoginAsync(_user, _pass);
        if (!login.IsSuccess || string.IsNullOrEmpty(api.Token)) { Console.WriteLine("登录失败：" + login.Msg); return 1; }
        store.Save(settings);
        store.SaveToken(api.Token);
        try { File.WriteAllText(Path.Combine(store.Dir, "probe-check.txt"), "ok " + DateTime.Now); }
        catch (Exception ex) { Console.WriteLine("direct write failed: " + ex.Message); }
        Console.WriteLine($"seeded：{_baseUrl} / {_user} -> {store.Dir}");
        Console.WriteLine($"settings={File.Exists(store.SettingsPath)} token={File.Exists(store.TokenPath)} check={File.Exists(Path.Combine(store.Dir, "probe-check.txt"))} err={store.LastError ?? "(none)"}");
        return 0;
    }

    /// <summary>开发用：搜索剧集 → 列出第一季分集 guid 与当前进度；带 --set-ts N 时把每集进度写为 N（用于还原测试数据）。</summary>
    private static async Task<int> RunTvAsync()
    {
        using var api = new FnApiClient(_baseUrl);
        var login = await api.LoginAsync(_user, _pass);
        if (!login.IsSuccess) { Console.WriteLine("login failed: " + login.Msg); return 1; }
        var sr = await api.SearchAsync(_query);
        if (!sr.IsSuccess || sr.Data is null) { Console.WriteLine("search failed: " + sr.Msg); return 1; }
        var tv = sr.Data.FirstOrDefault(x => x.Type == "TV" && x.Title.Contains(_query, StringComparison.OrdinalIgnoreCase))
                 ?? sr.Data.FirstOrDefault(x => x.Type == "TV");
        if (tv is null) { Console.WriteLine("no TV found for: " + _query); return 1; }
        Console.WriteLine($"TV: {tv.Title} guid={tv.Guid}");
        var seasons = await api.GetSeasonsAsync(tv.Guid);
        if (!seasons.IsSuccess || seasons.Data is null || seasons.Data.Count == 0) { Console.WriteLine("no seasons: " + seasons.Msg); return 1; }
        var season = seasons.Data[0];
        var eps = await api.GetEpisodesAsync(season.Guid);
        if (!eps.IsSuccess || eps.Data is null) { Console.WriteLine("no episodes: " + eps.Msg); return 1; }
        foreach (var ep in eps.Data.OrderBy(e => e.EpisodeNumber))
        {
            var pi = await api.GetPlayInfoAsync(ep.Guid);
            if (_setTs is long target && pi.IsSuccess && pi.Data is not null)
            {
                var p = pi.Data;
                var rec = await api.RecordPlayAsync(new PlayRecordRequest
                {
                    ItemGuid = p.Guid, MediaGuid = p.MediaGuid, VideoGuid = p.VideoGuid, AudioGuid = p.AudioGuid,
                    SubtitleGuid = p.SubtitleGuid, PlayLink = api.Host, Ts = target, Duration = p.Item?.Duration ?? 0,
                });
                Console.WriteLine($"EP {ep.EpisodeNumber:00} {ep.Guid} -> set ts={target} code={rec.Code}");
            }
            else
            {
                Console.WriteLine($"EP {ep.EpisodeNumber:00} {ep.Guid} ts={(pi.IsSuccess && pi.Data is not null ? pi.Data.Ts : -1)} title={ep.Title}");
            }
        }
        return 0;
    }

    private static async Task<int> RunCoreAsync()
    {
        using var api = new FnApiClient(_baseUrl);
        var login = await api.LoginAsync(_user, _pass);
        if (!login.IsSuccess) { Console.WriteLine("登录失败：" + login.Msg); return 1; }
        Console.WriteLine($"login ok tokenLen={api.Token?.Length}");

        var dbs = await api.GetMediaDbsAsync();
        if (!dbs.IsSuccess || dbs.Data is null) { Console.WriteLine("mediadb 失败：" + dbs.Msg); return 1; }
        Console.WriteLine("媒体库：" + string.Join(" / ", dbs.Data.Select(d => $"{d.Title}[{d.Category}]")));
        var items = await api.GetItemsAsync(dbs.Data[0].Guid, 1, 3);
        if (!items.IsSuccess || items.Data is null) { Console.WriteLine("item/list 失败：" + items.Msg); return 1; }
        Console.WriteLine($"条目：total={items.Data.Total} " + string.Join(" / ", items.Data.List.Select(x => x.Title)));

        var (_, pi, sd, src) = await ConnectAsync();
        Console.WriteLine($"play/info：{pi.Item?.Title} media={pi.MediaGuid} ts={pi.Ts} duration={pi.Item?.Duration}");
        Console.WriteLine($"stream：codec={sd.VideoStream?.CodecName} {sd.VideoStream?.Width}x{sd.VideoStream?.Height} bitDepth={sd.VideoStream?.BitDepth} audio={string.Join(",", sd.AudioStreams.Select(a => a.CodecName))} subs={sd.SubtitleStreams.Count} cloud={sd.CloudStorageInfo is not null} directLinks={sd.DirectLinkQualities.Count}");
        Console.WriteLine($"source：cloud={src.IsCloudDirect} headers={src.HeaderFields.Count} url={src.Url}");

        using var http = new HttpClient();
        using (var req = new HttpRequestMessage(HttpMethod.Get, src.Url))
        {
            foreach (var hf in src.HeaderFields)
            {
                int idx = hf.IndexOf(':');
                if (idx > 0) req.Headers.TryAddWithoutValidation(hf[..idx], hf[(idx + 1)..]);
            }
            req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, 1023);
            using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
            Console.WriteLine($"range：HTTP {(int)resp.StatusCode} len={resp.Content.Headers.ContentLength} range={resp.Content.Headers.ContentRange}");
        }

        if (_setTs is long target)
        {
            var rec = await api.RecordPlayAsync(new PlayRecordRequest
            {
                ItemGuid = pi.Guid, MediaGuid = pi.MediaGuid, VideoGuid = pi.VideoGuid, AudioGuid = pi.AudioGuid,
                SubtitleGuid = pi.SubtitleGuid, PlayLink = api.Host, Ts = target, Duration = pi.Item?.Duration ?? 0,
            });
            var back = (await api.GetPlayInfoAsync(_itemGuid)).Data!;
            var cw = (await api.GetContinueWatchingAsync()).Data ?? new();
            Console.WriteLine($"set-ts：target={target} code={rec.Code} server={back.Ts} continueContains={cw.Any(x => x.Guid == _itemGuid)}");
            return 0;
        }

        if (_writeProgress)
        {
            long original = pi.Ts;
            long duration = pi.Item?.Duration ?? 0;
            long testTs = Math.Min(Math.Max(1, duration - 10), Math.Max(original + 11, 11));
            var rep = new ProgressReporter(api, pi);
            await rep.ReportAsync(testTs, duration, force: true);
            var after = (await api.GetPlayInfoAsync(_itemGuid)).Data!;
            Console.WriteLine($"record：原 ts={original} → 写入 {testTs} → 服务端读回 ts={after.Ts}");
            var cw = (await api.GetContinueWatchingAsync()).Data ?? new();
            Console.WriteLine($"continue-watching：包含该条目={cw.Any(x => x.Guid == _itemGuid)} 总数={cw.Count}");
            // 还原
            var restore = await api.RecordPlayAsync(new PlayRecordRequest
            {
                ItemGuid = pi.Guid, MediaGuid = pi.MediaGuid, VideoGuid = pi.VideoGuid, AudioGuid = pi.AudioGuid,
                SubtitleGuid = pi.SubtitleGuid, PlayLink = api.Host, Ts = original, Duration = duration,
            });
            var restored = (await api.GetPlayInfoAsync(_itemGuid)).Data!;
            Console.WriteLine($"restore：code={restore.Code} 还原后服务端 ts={restored.Ts}");
        }
        return 0;
    }

    private static async Task<int> RunPlayerAsync()
    {
        var (api, pi, sd, src) = await ConnectAsync(playTest: true);
        using var _api = api;
        Console.WriteLine($"play/info：{pi.Item?.Title} ts={pi.Ts} duration={pi.Item?.Duration}");
        Console.WriteLine($"stream：codec={sd.VideoStream?.CodecName} {sd.VideoStream?.Width}x{sd.VideoStream?.Height} bitDepth={sd.VideoStream?.BitDepth}");
        Console.WriteLine($"source：cloud={src.IsCloudDirect} url={src.Url} headers={src.HeaderFields.Count}");

        long originalTs = pi.Ts;
        long duration = pi.Item?.Duration ?? 0;
        var tcs = new TaskCompletionSource<bool>();
        var form = new Form
        {
            Text = "FntvProbe · " + (pi.Item?.Title ?? "player"),
            Width = 1280,
            Height = 720,
            StartPosition = FormStartPosition.CenterScreen,
            BackColor = Color.Black,
        };
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = Color.Black };
        form.Controls.Add(panel);

        form.Shown += async (_, _) =>
        {
            MpvController? mpv = null;
            try
            {
                var settings = new AppSettings { HwdecMode = "auto", Vo = "gpu-next", CacheMb = 512, Volume = 60 };
                mpv = new MpvController();
                mpv.LogMessage += t => Console.WriteLine("[mpv] " + t);
                mpv.Initialize(panel.Handle.ToInt64(), settings);
                mpv.SetProperty("volume", "60");
                mpv.Load(src.Url, pi.Ts, src.HeaderFields);
                Console.WriteLine("mpv load sent");
                var sw = Stopwatch.StartNew();
                double maxPos = 0;
                bool logged = false, recorded = false;
                long recordedTs = 0;
                while (sw.Elapsed.TotalSeconds < _seconds + 8)
                {
                    await Task.Delay(400);
                    double pos = mpv.TimePos;
                    if (double.IsNaN(pos)) continue;
                    maxPos = Math.Max(maxPos, pos);
                    if (!logged && sw.Elapsed.TotalSeconds > 4.0)
                    {
                        logged = true;
                        Console.WriteLine($"state：hwdec={mpv.HwdecCurrent} vo={mpv.VoCurrent} codec={mpv.VideoCodec} {mpv.GetProperty("width")}x{mpv.GetProperty("height")} fps={mpv.GetDouble("estimated-vf-fps"):0.0} drops={mpv.GetProperty("frame-drop-count")}/{mpv.GetProperty("decoder-frame-drop-count")} pos={pos:0.00}");
                    }
                    if (_writeProgress && !recorded && pos >= 7.0)
                    {
                        recorded = true;
                        recordedTs = (long)Math.Round(pos);
                        var rep = new ProgressReporter(api, pi);
                        await rep.ReportAsync(recordedTs, duration, force: true);
                        Console.WriteLine($"record during playback：ts={recordedTs}");
                    }
                    if (pos >= Math.Max(9.0, _seconds))
                    {
                        Console.WriteLine($"played：maxPos={maxPos:0.00} hwdec={mpv.HwdecCurrent} drops={mpv.GetProperty("frame-drop-count")}");
                        break;
                    }
                }
                if (maxPos < 1.0) Console.WriteLine("RESULT: playback did not start (pos stayed NaN/0)");
                mpv.Dispose();
                mpv = null;
                form.Close();
                tcs.TrySetResult(true);
            }
            catch (Exception ex)
            {
                Console.WriteLine("PLAYER ERROR: " + ex);
                try { mpv?.Dispose(); } catch { }
                form.Close();
                tcs.TrySetResult(false);
            }
        };

        Application.Run(form);
        bool ok = await tcs.Task;
        if (!ok) return 1;

        if (_writeProgress)
        {
            await Task.Delay(300);
            var after = (await api.GetPlayInfoAsync(_itemGuid)).Data!;
            Console.WriteLine($"server readback after playback：ts={after.Ts}");
            var cw = (await api.GetContinueWatchingAsync()).Data ?? new();
            var cwItem = cw.FirstOrDefault(x => x.Guid == _itemGuid);
            Console.WriteLine($"continue-watching：contains={cwItem is not null} ts={(cwItem?.Ts.ToString() ?? "-")} total={cw.Count}");
            var restore = await api.RecordPlayAsync(new PlayRecordRequest
            {
                ItemGuid = pi.Guid, MediaGuid = pi.MediaGuid, VideoGuid = pi.VideoGuid, AudioGuid = pi.AudioGuid,
                SubtitleGuid = pi.SubtitleGuid, PlayLink = api.Host, Ts = originalTs, Duration = duration,
            });
            var restored = (await api.GetPlayInfoAsync(_itemGuid)).Data!;
            Console.WriteLine($"restore：code={restore.Code} 还原后 ts={restored.Ts}");
        }
        return 0;
    }
}
