using System.Runtime.InteropServices;

namespace FntvWin.Player;

/// <summary>libmpv 客户端 API 的最小 P/Invoke 封装（libmpv-2.dll，x64）。</summary>
internal static class MpvNative
{
    private const string Dll = "libmpv-2.dll";

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_create")]
    public static extern IntPtr Create();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_initialize")]
    public static extern int Initialize(IntPtr ctx);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_set_option_string")]
    public static extern int SetOptionString(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_set_property_string")]
    public static extern int SetPropertyString(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_get_property_string")]
    public static extern IntPtr GetPropertyString(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    /// <summary>format: 5 = MPV_FORMAT_DOUBLE。</summary>
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_get_property")]
    public static extern int GetProperty(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int format, out double data);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_command")]
    public static extern int Command(IntPtr ctx, IntPtr args);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_free")]
    public static extern void Free(IntPtr data);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_wait_event")]
    public static extern IntPtr WaitEvent(IntPtr ctx, double timeout);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_request_log_messages")]
    public static extern int RequestLogMessages(IntPtr ctx, [MarshalAs(UnmanagedType.LPUTF8Str)] string minLevel);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "mpv_terminate_destroy")]
    public static extern void TerminateDestroy(IntPtr ctx);
}

[StructLayout(LayoutKind.Sequential)]
internal struct MpvEvent
{
    public int EventId;
    public int Error;
    public ulong ReplyUserData;
    public IntPtr Data;
}
