namespace Winna.Core.Settings;

public sealed record AppSettings
{
    public double Volume { get; init; } = 100;

    public double PlaybackSpeed { get; init; } = 1;

    public bool PlaylistVisible { get; init; }

    public bool ResumePlayback { get; init; } = true;

    public bool AutoHidePlaybackBar { get; init; } = true;

    public bool AutoHideTitleBar { get; init; } = true;

    public bool AutoLoadSiblingVideos { get; init; } = true;

    public bool AutoPlayNext { get; init; } = true;

    public int SubtitleFontSize { get; init; } = 55;

    public int SubtitlePosition { get; init; } = 90;
}
