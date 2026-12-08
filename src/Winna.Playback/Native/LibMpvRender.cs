using System.Runtime.InteropServices;

namespace Winna.Playback.Native;

internal enum MpvRenderParamType
{
    Invalid = 0,
    ApiType = 1,
    FlipY = 4,
    D3D11InitParams = 21,
    D3D11Fbo = 22,
}

[StructLayout(LayoutKind.Sequential)]
internal struct MpvRenderParam(MpvRenderParamType type, IntPtr data)
{
    public MpvRenderParamType Type = type;
    public IntPtr Data = data;
}

[StructLayout(LayoutKind.Sequential)]
internal struct MpvD3D11InitParams
{
    public IntPtr Device;
}

[StructLayout(LayoutKind.Sequential)]
internal struct MpvD3D11Fbo
{
    public IntPtr Texture;
}

internal static partial class LibMpv
{
    [LibraryImport("mpv-2", EntryPoint = "mpv_render_context_create")]
    internal static unsafe partial int RenderContextCreate(
        out IntPtr result,
        IntPtr mpvHandle,
        MpvRenderParam* parameters);

    [LibraryImport("mpv-2", EntryPoint = "mpv_render_context_set_update_callback")]
    internal static partial void RenderContextSetUpdateCallback(
        IntPtr context,
        IntPtr callback,
        IntPtr callbackContext);

    [LibraryImport("mpv-2", EntryPoint = "mpv_render_context_render")]
    internal static unsafe partial int RenderContextRender(
        IntPtr context,
        MpvRenderParam* parameters);

    [LibraryImport("mpv-2", EntryPoint = "mpv_render_context_report_swap")]
    internal static partial void RenderContextReportSwap(IntPtr context);

    [LibraryImport("mpv-2", EntryPoint = "mpv_render_context_free")]
    internal static partial void RenderContextFree(IntPtr context);
}
