using System.Runtime.InteropServices;

namespace Winna.Playback.Native;

internal static partial class LibMpv
{
    static LibMpv()
    {
        LibMpvResolver.Register();
    }

    [LibraryImport("mpv-2", EntryPoint = "mpv_create")]
    internal static partial IntPtr Create();

    [LibraryImport("mpv-2", EntryPoint = "mpv_initialize")]
    internal static partial int Initialize(IntPtr handle);

    [LibraryImport("mpv-2", EntryPoint = "mpv_terminate_destroy")]
    internal static partial void TerminateDestroy(IntPtr handle);

    [LibraryImport("mpv-2", EntryPoint = "mpv_set_option_string", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SetOptionString(IntPtr handle, string name, string value);

    [LibraryImport("mpv-2", EntryPoint = "mpv_command")]
    private static partial int CommandNative(IntPtr handle, IntPtr arguments);

    [LibraryImport("mpv-2", EntryPoint = "mpv_get_property_string", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr GetPropertyStringNative(IntPtr handle, string name);

    [LibraryImport("mpv-2", EntryPoint = "mpv_set_property_string", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SetPropertyString(IntPtr handle, string name, string value);

    [LibraryImport("mpv-2", EntryPoint = "mpv_error_string")]
    private static partial IntPtr ErrorStringNative(int error);

    [LibraryImport("mpv-2", EntryPoint = "mpv_free")]
    private static partial void Free(IntPtr data);

    internal static void Command(IntPtr handle, params string[] arguments)
    {
        var strings = new IntPtr[arguments.Length + 1];
        var array = Marshal.AllocCoTaskMem(IntPtr.Size * strings.Length);
        try
        {
            for (var index = 0; index < arguments.Length; index++)
            {
                strings[index] = Marshal.StringToCoTaskMemUTF8(arguments[index]);
            }

            strings[^1] = IntPtr.Zero;
            Marshal.Copy(strings, 0, array, strings.Length);
            Check(CommandNative(handle, array));
        }
        finally
        {
            foreach (var value in strings)
            {
                if (value != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(value);
                }
            }

            Marshal.FreeCoTaskMem(array);
        }
    }

    internal static string? GetPropertyString(IntPtr handle, string name)
    {
        var value = GetPropertyStringNative(handle, name);
        if (value == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUTF8(value);
        }
        finally
        {
            Free(value);
        }
    }

    internal static string ErrorString(int error)
    {
        return Marshal.PtrToStringUTF8(ErrorStringNative(error)) ?? $"Unknown mpv error ({error})";
    }

    internal static void Check(int error)
    {
        if (error < 0)
        {
            throw new MpvException(ErrorString(error), error);
        }
    }
}
