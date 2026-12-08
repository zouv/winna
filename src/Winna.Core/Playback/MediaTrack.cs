namespace Winna.Core.Playback;

public enum MediaTrackKind
{
    Video,
    Audio,
    Subtitle,
}

public sealed record MediaTrack(
    long Id,
    MediaTrackKind Kind,
    string? Title,
    string? Language,
    bool IsSelected)
{
    public string DisplayName
    {
        get
        {
            var parts = new[] { Title, Language?.ToUpperInvariant() }
                .Where(part => !string.IsNullOrWhiteSpace(part));
            var label = string.Join(" · ", parts);
            return string.IsNullOrEmpty(label) ? $"{Kind} {Id}" : $"#{Id} {label}";
        }
    }
}
