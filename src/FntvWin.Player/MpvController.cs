using System.Globalization;
using System.Runtime.InteropServices;
using FntvWin.Core;

namespace FntvWin.Player;

/// <summary>
/// libmpv 播放控制器：负责初始化（D3D11 + 硬解策略）、加载直链、属性轮询与事件分发。
/// 渲染嵌入到调用方提供的 HWND（WPF 里用 WindowsFormsHost 的 Panel.Handle）。
/// </summary>
public sealed class MpvController : IDisposable
{
    private IntPtr _ctx;
    private Task? _eventTask;
    private volatile bool _disposed;

    /// <summary>mpv 结束一个文件：reason 0=eof, 2=stop, 3=quit, 4=error；error 为 mpv_error 码。</summary>
    public event Action<int, int>? EndFile;
    public event Action<string>? LogMessage;

    public bool IsInitialized => _ctx != IntPtr.Zero && !_disposed;

    public void Initialize(long windowId, AppSettings settings)
    {
        if (_ctx != IntPtr.Zero) return;
        _ctx = MpvNative.Create();
        if (_ctx == IntPtr.Zero) throw new InvalidOperationException("mpv_create 失败：无法加载 libmpv-2.dll");

        SetOption("config", "no");
        SetOption("terminal", "no");
        SetOption("msg-level", "all=info");
        SetOption("vo", string.IsNullOrWhiteSpace(settings.Vo) ? "gpu-next" : settings.Vo);
        SetOption("gpu-api", "d3d11");
        SetOption("hwdec", settings.EffectiveHwdec);
        SetOption("hwdec-codecs", "all");
        SetOption("vd-lavc-dr", "yes");
        // 控件由 PlayerOverlay 自绘，关闭 mpv 自带 OSC 与内建键鼠处理，避免双层控件
        SetOption("osc", "no");
        SetOption("osd-level", "1");
        SetOption("osd-bar", "yes");
        SetOption("input-default-bindings", "no");
        SetOption("input-vo-keyboard", "no");
        SetOption("cursor-autohide", "no");
        SetOption("cache", "yes");
        SetOption("demuxer-max-bytes", $"{Math.Max(64, settings.CacheMb)}MiB");
        SetOption("demuxer-readahead-secs", "30");
        SetOption("target-colorspace-hint", "yes");
        SetOption("tone-mapping", "bt.2390");
        SetOption("hdr-compute-peak", "yes");
        SetOption("keep-open", "no");
        SetOption("force-window", "yes");
        SetOption("save-position-on-quit", "no");
        SetOption("volume", Math.Clamp(settings.Volume, 0, 150).ToString(CultureInfo.InvariantCulture));
        SetOption("background-color", "#000000");
        if (!string.IsNullOrWhiteSpace(settings.PreferredGpu))
            SetOption("d3d11-adapter", settings.PreferredGpu);
        SetOption("wid", windowId.ToString(CultureInfo.InvariantCulture));

        int err = MpvNative.Initialize(_ctx);
        if (err < 0)
        {
            Cleanup();
            throw new InvalidOperationException($"mpv_initialize 失败（error={err}）");
        }
        MpvNative.RequestLogMessages(_ctx, "warn");
        _eventTask = Task.Factory.StartNew(EventLoop, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    private void SetOption(string name, string value)
    {
        if (_ctx == IntPtr.Zero) return;
        int err = MpvNative.SetOptionString(_ctx, name, value);
        if (err < 0) LogMessage?.Invoke($"mpv 选项 {name}={value} 设置失败（{err}）");
    }

    private void EventLoop()
    {
        while (true)
        {
            IntPtr evPtr;
            try { evPtr = MpvNative.WaitEvent(_ctx, 0.2); }
            catch { break; }
            if (evPtr == IntPtr.Zero) continue;
            var ev = Marshal.PtrToStructure<MpvEvent>(evPtr);
            if (ev.EventId == 0)
            {
                if (_disposed) break;
                continue;
            }
            if (ev.EventId == 1) break; // MPV_EVENT_SHUTDOWN
            if (ev.EventId == 7 && ev.Data != IntPtr.Zero) // MPV_EVENT_END_FILE
            {
                int reason = Marshal.ReadInt32(ev.Data, 0);
                int error = Marshal.ReadInt32(ev.Data, 4);
                try { EndFile?.Invoke(reason, error); } catch { }
            }
            else if (ev.EventId == 2 && ev.Data != IntPtr.Zero) // MPV_EVENT_LOG_MESSAGE
            {
                try
                {
                    string? level = Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(ev.Data, 8));
                    string? text = Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(ev.Data, 16));
                    if (string.IsNullOrEmpty(text)) continue;
                    if (level is "error" or "fatal" || text.Contains("error", StringComparison.OrdinalIgnoreCase))
                        LogMessage?.Invoke(text);
                }
                catch { }
            }
        }
    }

    public int Command(params string[] args)
    {
        if (_ctx == IntPtr.Zero) return -1;
        int n = args.Length;
        IntPtr[] ptrs = new IntPtr[n + 1];
        try
        {
            for (int i = 0; i < n; i++) ptrs[i] = Marshal.StringToCoTaskMemUTF8(args[i]);
            ptrs[n] = IntPtr.Zero;
            IntPtr mem = Marshal.AllocHGlobal(IntPtr.Size * (n + 1));
            try
            {
                Marshal.Copy(ptrs, 0, mem, n + 1);
                return MpvNative.Command(_ctx, mem);
            }
            finally { Marshal.FreeHGlobal(mem); }
        }
        finally
        {
            foreach (var p in ptrs) if (p != IntPtr.Zero) Marshal.FreeCoTaskMem(p);
        }
    }

    public void SetProperty(string name, string value)
    {
        if (_ctx == IntPtr.Zero) return;
        int err = MpvNative.SetPropertyString(_ctx, name, value);
        if (err < 0) LogMessage?.Invoke($"mpv 属性 {name} 设置失败（{err}）");
    }

    public string? GetProperty(string name)
    {
        if (_ctx == IntPtr.Zero) return null;
        IntPtr p = MpvNative.GetPropertyString(_ctx, name);
        if (p == IntPtr.Zero) return null;
        try { return Marshal.PtrToStringUTF8(p); }
        finally { MpvNative.Free(p); }
    }

    public double GetDouble(string name)
    {
        if (_ctx == IntPtr.Zero) return double.NaN;
        try
        {
            int err = MpvNative.GetProperty(_ctx, name, 5, out double v);
            return err == 0 ? v : double.NaN;
        }
        catch { return double.NaN; }
    }

    public bool IsPaused => string.Equals(GetProperty("pause"), "yes", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(GetProperty("pause"), "true", StringComparison.OrdinalIgnoreCase);

    public bool IsEof => string.Equals(GetProperty("eof-reached"), "yes", StringComparison.OrdinalIgnoreCase)
                         || string.Equals(GetProperty("eof-reached"), "true", StringComparison.OrdinalIgnoreCase);

    public double TimePos => GetDouble("time-pos");
    public double Duration => GetDouble("duration");
    public string HwdecCurrent => GetProperty("hwdec-current") ?? "";
    public string VideoCodec => GetProperty("video-codec") ?? "";
    public string VoCurrent => GetProperty("current-vo") ?? "";

    public void Load(string url, double startSeconds, IEnumerable<string> headerFields)
    {
        var fields = headerFields.Where(f => !string.IsNullOrWhiteSpace(f)).ToList();
        if (fields.Count > 0) SetProperty("http-header-fields", string.Join(",", fields));
        SetProperty("start", startSeconds > 0.5 ? startSeconds.ToString("0.###", CultureInfo.InvariantCulture) : "0");
        int err = Command("loadfile", url, "replace");
        if (err < 0) LogMessage?.Invoke($"loadfile 失败（{err}）：{url}");
    }

    public void TogglePause() => SetProperty("pause", IsPaused ? "no" : "yes");
    public void SetPaused(bool paused) => SetProperty("pause", paused ? "yes" : "no");
    public void SeekRelative(double seconds) => Command("seek", seconds.ToString("0.###", CultureInfo.InvariantCulture), "relative");
    public void SeekAbsolute(double seconds) => Command("seek", seconds.ToString("0.###", CultureInfo.InvariantCulture), "absolute");
    public void SetVolume(int volume) => SetProperty("volume", Math.Clamp(volume, 0, 150).ToString(CultureInfo.InvariantCulture));
    public void CycleAudio() => Command("cycle", "audio");
    public void CycleSub() => Command("cycle", "sub");
    public void Stop() => Command("stop");

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { if (_ctx != IntPtr.Zero) Command("quit"); } catch { }
        try { _eventTask?.Wait(2000); } catch { }
        Cleanup();
    }

    private void Cleanup()
    {
        if (_ctx == IntPtr.Zero) return;
        try { MpvNative.TerminateDestroy(_ctx); } catch { }
        _ctx = IntPtr.Zero;
    }
}
