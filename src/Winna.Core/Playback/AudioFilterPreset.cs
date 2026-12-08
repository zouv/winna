namespace Winna.Core.Playback;

public sealed record AudioFilterPreset(string Name, string Filter)
{
    public static IReadOnlyList<AudioFilterPreset> All { get; } =
    [
        new("Off", string.Empty),
        new("Normalize", "dynaudnorm"),
        new("Bass boost", "lavfi=[bass=g=6]"),
        new("Vocal boost", "lavfi=[equalizer=f=3000:width_type=o:width=2:g=4]"),
    ];

    public override string ToString() => Name;
}
