using System.Globalization;

namespace Winna.Core.Playback;

public static class MediaDetailsFormatter
{
    public static string Resolution(int width, int height) =>
        width > 0 && height > 0 ? $"{width} × {height}" : "—";

    public static string FrameRate(double framesPerSecond) =>
        double.IsFinite(framesPerSecond) && framesPerSecond > 0
            ? framesPerSecond.ToString("0.###", CultureInfo.InvariantCulture) + " fps"
            : "—";

    public static string FileSize(long bytes)
    {
        if (bytes <= 0)
        {
            return "—";
        }

        string[] units = ["B", "KiB", "MiB", "GiB", "TiB"];
        var value = (double)bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return value.ToString(unit == 0 ? "0" : "0.##", CultureInfo.InvariantCulture) + " " + units[unit];
    }
}
