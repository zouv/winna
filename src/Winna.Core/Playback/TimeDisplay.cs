using System.Globalization;

namespace Winna.Core.Playback;

public static class TimeDisplay
{
    public static string Format(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0 || seconds > TimeSpan.MaxValue.TotalSeconds)
        {
            return "--:--";
        }

        var value = TimeSpan.FromSeconds(Math.Max(0, Math.Floor(seconds)));
        return value.TotalHours >= 1
            ? ((int)value.TotalHours).ToString(CultureInfo.InvariantCulture)
                + value.ToString(@"\:mm\:ss", CultureInfo.InvariantCulture)
            : value.ToString(@"mm\:ss", CultureInfo.InvariantCulture);
    }
}
