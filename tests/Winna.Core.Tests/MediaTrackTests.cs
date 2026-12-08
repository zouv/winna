using Winna.Core.Playback;
using Xunit;

namespace Winna.Core.Tests;

public sealed class MediaTrackTests
{
    [Fact]
    public void DisplayName_UsesTitleAndLanguage()
    {
        var track = new MediaTrack(2, MediaTrackKind.Audio, "Director commentary", "en", true);
        Assert.Equal("#2 Director commentary · EN", track.DisplayName);
    }

    [Fact]
    public void DisplayName_UsesFallback()
    {
        var track = new MediaTrack(3, MediaTrackKind.Subtitle, null, null, false);
        Assert.Equal("Subtitle 3", track.DisplayName);
    }

    [Fact]
    public void PlayerState_DefaultsToNormalSpeed()
    {
        Assert.Equal(1, PlayerState.Empty.PlaybackSpeed);
    }

    [Fact]
    public void Chapter_DisplayStart_FormatsTime()
    {
        var chapter = new PlaybackChapter(0, "Opening", 90);
        Assert.Equal("01:30", chapter.DisplayStart);
    }

    [Fact]
    public void AudioFilterPresets_StartWithOff()
    {
        var first = AudioFilterPreset.All[0];
        Assert.Equal("Off", first.Name);
        Assert.Empty(first.Filter);
    }
}
