using System.Runtime.InteropServices;

namespace Winna.Playback.Native;

internal static class LibMpvResolver
{
    private const string LibraryName = "mpv-2";
    private static int registered;

    internal static void Register()
    {
        if (Interlocked.Exchange(ref registered, 1) == 1)
        {
            return;
        }

        NativeLibrary.SetDllImportResolver(typeof(LibMpvResolver).Assembly, Resolve);
    }

    private static IntPtr Resolve(string libraryName, System.Reflection.Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!string.Equals(libraryName, LibraryName, StringComparison.OrdinalIgnoreCase))
        {
            return IntPtr.Zero;
        }

        var directories = new List<string> { AppContext.BaseDirectory };
        if (Environment.GetEnvironmentVariable("WINNA_LIBMPV_DIR") is { Length: > 0 } customDirectory)
        {
            directories.Insert(0, customDirectory);
        }

        var dependencyDirectory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "libmpv"));
        directories.Add(dependencyDirectory);

        foreach (var directory in directories.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var fileName in new[] { "libmpv-2.dll", "mpv-2.dll", "libmpv-1.dll", "mpv-1.dll" })
            {
                var candidate = Path.Combine(directory, fileName);
                if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out var handle))
                {
                    return handle;
                }
            }
        }

        if (NativeLibrary.TryLoad("libmpv-2.dll", out var systemHandle)
            || NativeLibrary.TryLoad("mpv-2.dll", out systemHandle)
            || NativeLibrary.TryLoad("libmpv-1.dll", out systemHandle)
            || NativeLibrary.TryLoad("mpv-1.dll", out systemHandle))
        {
            return systemHandle;
        }

        return IntPtr.Zero;
    }
}
