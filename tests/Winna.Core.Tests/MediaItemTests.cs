using Winna.Core.Playback;
using Xunit;

namespace Winna.Core.Tests;

public sealed class MediaItemTests
{
    [Fact]
    public void Title_LocalFile_UsesFileName()
    {
        var item = new MediaItem(@"C:\media\example.mkv");
        Assert.Equal("example.mkv", item.Title);
    }

    [Fact]
    public void Title_FileUrl_UsesLocalFileName()
    {
        var item = new MediaItem("file:///C:/media/example.mkv");
        Assert.Equal("example.mkv", item.Title);
    }

    [Fact]
    public void Title_WebUrl_UsesHostAndPath()
    {
        var item = new MediaItem("https://example.com/watch?v=123");
        Assert.Equal("example.com/watch", item.Title);
    }

    [Fact]
    public void PlayerState_DefaultsToEmpty()
    {
        var state = PlayerState.Empty;
        Assert.Equal(PlaybackStatus.Empty, state.Status);
        Assert.False(state.HasMedia);
        Assert.Equal(100, state.Volume);
    }

    [Theory]
    [InlineData(0, 0, "—")]
    [InlineData(1920, 1080, "1920 × 1080")]
    public void Resolution_FormatsDimensions(int width, int height, string expected)
    {
        Assert.Equal(expected, MediaDetailsFormatter.Resolution(width, height));
    }

    [Theory]
    [InlineData(0, "—")]
    [InlineData(23.976, "23.976 fps")]
    public void FrameRate_FormatsValue(double value, string expected)
    {
        Assert.Equal(expected, MediaDetailsFormatter.FrameRate(value));
    }

    [Theory]
    [InlineData(0, "—")]
    [InlineData(1024, "1 KiB")]
    [InlineData(1536, "1.5 KiB")]
    [InlineData(2L * 1024 * 1024 * 1024, "2 GiB")]
    public void FileSize_FormatsValue(long bytes, string expected)
    {
        Assert.Equal(expected, MediaDetailsFormatter.FileSize(bytes));
    }
}
