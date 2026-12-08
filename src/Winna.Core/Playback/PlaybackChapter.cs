namespace Winna.Core.Playback;

public sealed record PlaybackChapter(long Index, string Title, double StartSeconds)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string DisplayStart => TimeDisplay.Format(StartSeconds);
}
