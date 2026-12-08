namespace Winna.Core.Settings;

public sealed record AppSettings
{
    public double Volume { get; init; } = 100;

    public double PlaybackSpeed { get; init; } = 1;

    public bool PlaylistVisible { get; init; } = true;

    public bool ResumePlayback { get; init; } = true;

    public int SubtitleFontSize { get; init; } = 55;

    public int SubtitlePosition { get; init; } = 90;
}
