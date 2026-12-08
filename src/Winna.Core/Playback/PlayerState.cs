namespace Winna.Core.Playback;

public sealed record PlayerState
{
    public static PlayerState Empty { get; } = new();

    public PlaybackStatus Status { get; init; } = PlaybackStatus.Empty;

    public string MediaTitle { get; init; } = string.Empty;

    public double PositionSeconds { get; init; }

    public double DurationSeconds { get; init; }

    public double Volume { get; init; } = 100;

    public double PlaybackSpeed { get; init; } = 1;

    public int TrackCount { get; init; }

    public int ChapterCount { get; init; }

    public double AudioDelaySeconds { get; init; }

    public double SubtitleDelaySeconds { get; init; }

    public int VideoWidth { get; init; }

    public int VideoHeight { get; init; }

    public string? VideoCodec { get; init; }

    public string? AudioCodec { get; init; }

    public double FrameRate { get; init; }

    public long FileSizeBytes { get; init; }

    public string? ErrorMessage { get; init; }

    public bool HasMedia => Status is PlaybackStatus.Playing or PlaybackStatus.Paused
        or PlaybackStatus.Loading or PlaybackStatus.Ended;
}
