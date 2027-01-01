using System.Text.Json;

namespace FntvWin.Core;

/// <summary>未成功上报进度的本地离线队列（只存待补报，不是进度的事实来源）。</summary>
public sealed class PendingProgressStore
{
    private readonly string _path;
    private readonly List<PlayRecordRequest> _items = new();
    private static readonly JsonSerializerOptions Opts = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public PendingProgressStore(string path)
    {
        _path = path;
        Load();
    }

    public IReadOnlyList<PlayRecordRequest> Items => _items;

    private void Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                var list = JsonSerializer.Deserialize<List<PlayRecordRequest>>(File.ReadAllText(_path), Opts);
                if (list is not null) _items.AddRange(list);
            }
        }
        catch { }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_items, Opts));
        }
        catch { }
    }

    public void AddOrReplace(PlayRecordRequest req)
    {
        int i = _items.FindIndex(x => x.ItemGuid == req.ItemGuid);
        if (i >= 0) _items[i] = req; else _items.Add(req);
    }

    public void Remove(string itemGuid) => _items.RemoveAll(x => x.ItemGuid == itemGuid);
}

public static class ProgressFlusher
{
    /// <summary>
    /// 补报离线进度：先读服务端当前 ts；服务端已更靠后则丢弃旧补报，绝不覆盖更新的记录。
    /// </summary>
    public static async Task<int> FlushAsync(FnApiClient api, PendingProgressStore store, CancellationToken ct = default)
    {
        int flushed = 0;
        foreach (var p in store.Items.ToList())
        {
            try
            {
                var pi = await api.GetPlayInfoAsync(p.ItemGuid, ct).ConfigureAwait(false);
                if (pi.IsSuccess && pi.Data is not null && pi.Data.Ts >= p.Ts)
                {
                    store.Remove(p.ItemGuid);
                    store.Save();
                    continue;
                }
                var r = await api.RecordPlayAsync(p, ct).ConfigureAwait(false);
                if (r.IsSuccess)
                {
                    store.Remove(p.ItemGuid);
                    store.Save();
                    flushed++;
                }
            }
            catch
            {
                // 保留，等待下次补报
            }
        }
        return flushed;
    }
}

/// <summary>
/// 把播放进度写进 NAS 飞牛影视（POST /v/api/v1/play/record）。
/// 播放中每 10 秒一次；暂停/拖动/切集/退出调用方以 force=true 立即上报；失败进入离线队列。
/// </summary>
public sealed class ProgressReporter
{
    private readonly FnApiClient _api;
    private readonly PlayInfoData _play;
    private readonly PendingProgressStore? _store;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private double _lastSent = -1;
    private DateTime _lastSentUtc = DateTime.MinValue;

    public long LastReportedTs => (long)Math.Max(0, _lastSent);

    public ProgressReporter(FnApiClient api, PlayInfoData play, PendingProgressStore? store = null)
    {
        _api = api;
        _play = play;
        _store = store;
    }

    public async Task ReportAsync(double positionSeconds, long? durationOverride = null, bool force = false, CancellationToken ct = default)
    {
        long ts = (long)Math.Max(0, Math.Round(positionSeconds));
        long duration = durationOverride ?? _play.Item?.Duration ?? 0;
        if (!force)
        {
            if (ts == (long)_lastSent) return;
            if ((DateTime.UtcNow - _lastSentUtc).TotalSeconds < 9.5) return;
        }

        var req = new PlayRecordRequest
        {
            ItemGuid = _play.Guid,
            MediaGuid = _play.MediaGuid,
            VideoGuid = _play.VideoGuid ?? "",
            AudioGuid = _play.AudioGuid ?? "",
            SubtitleGuid = _play.SubtitleGuid ?? "",
            PlayLink = _api.Host,
            Ts = ts,
            Duration = duration,
        };

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _lastSent = ts;
            _lastSentUtc = DateTime.UtcNow;
            // 先落盘再上报：进程在请求途中退出也不会丢最后一次进度；成功后移除。
            if (_store is not null)
            {
                _store.AddOrReplace(req);
                _store.Save();
            }
            try
            {
                var r = await _api.RecordPlayAsync(req, ct).ConfigureAwait(false);
                if (!r.IsSuccess)
                {
                    _store?.AddOrReplace(req);
                    _store?.Save();
                }
                else if (_store is not null)
                {
                    var existing = _store.Items.FirstOrDefault(x => x.ItemGuid == req.ItemGuid);
                    if (existing is not null && existing.Ts <= ts)
                    {
                        _store.Remove(req.ItemGuid);
                        _store.Save();
                    }
                }
            }
            catch
            {
                _store?.AddOrReplace(req);
                _store?.Save();
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}
