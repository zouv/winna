namespace Winna.Core.Playback;

public sealed record HistoryEntry(
    string Source,
    double PositionSeconds,
    double DurationSeconds,
    DateTimeOffset LastPlayedUtc)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Title => new MediaItem(Source).Title;

    [System.Text.Json.Serialization.JsonIgnore]
    public string ProgressText => $"{TimeDisplay.Format(PositionSeconds)} / {TimeDisplay.Format(DurationSeconds)}";
}
