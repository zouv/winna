using Winna.Core.Playback;
using Xunit;

namespace Winna.Core.Tests;

public sealed class MediaDirectoryScannerTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "WinnaTests", Guid.NewGuid().ToString("N"));

    public MediaDirectoryScannerTests()
    {
        Directory.CreateDirectory(directory);
    }

    [Fact]
    public void TryDiscover_ListsSiblingVideosInNaturalOrder()
    {
        var ep10 = Touch("Ep 10.mp4");
        var ep2 = Touch("Ep 2.mkv");
        var ep1 = Touch("ep 1.mp4");
        Touch("notes.txt");
        Directory.CreateDirectory(Path.Combine(directory, "sub"));
        Touch(Path.Combine("sub", "nested.mp4"));

        var result = MediaDirectoryScanner.TryDiscover(ep2);

        Assert.NotNull(result);
        Assert.Equal(["ep 1.mp4", "Ep 2.mkv", "Ep 10.mp4"], result!.Sources.Select(Path.GetFileName));
        Assert.Equal(1, result.CurrentIndex);
        Assert.Equal(ep2, result.Sources[result.CurrentIndex]);
        Assert.Equal(ep1, result.Sources[0]);
        Assert.Equal(ep10, result.Sources[2]);
    }

    [Fact]
    public void TryDiscover_FileUrl_ResolvesLocalPath()
    {
        var video = Touch("clip.mp4");
        var fileUrl = new Uri(video).AbsoluteUri;

        var result = MediaDirectoryScanner.TryDiscover(fileUrl);

        Assert.NotNull(result);
        Assert.Equal([video], result!.Sources);
        Assert.Equal(0, result.CurrentIndex);
    }

    [Fact]
    public void TryDiscover_NonVideoOrRemote_ReturnsNull()
    {
        var text = Touch("notes.txt");

        Assert.Null(MediaDirectoryScanner.TryDiscover(text));
        Assert.Null(MediaDirectoryScanner.TryDiscover("https://example.com/video.mp4"));
        Assert.Null(MediaDirectoryScanner.TryDiscover(Path.Combine(directory, "missing.mp4")));
    }

    [Fact]
    public void TryResolveLocalPath_DistinguishesLocalAndRemote()
    {
        Assert.True(MediaDirectoryScanner.TryResolveLocalPath(@"C:\media\clip.mkv", out var windowsPath));
        Assert.Equal(@"C:\media\clip.mkv", windowsPath);
        Assert.False(MediaDirectoryScanner.TryResolveLocalPath("https://example.com/a.mp4", out _));
    }

    [Theory]
    [InlineData("Ep 2.mp4", "Ep 10.mp4", -1)]
    [InlineData("Ep 10.mp4", "Ep 2.mp4", 1)]
    [InlineData("ep 2.mp4", "EP 02.mp4", 0)]
    [InlineData("a.mp4", "b.mp4", -1)]
    public void NaturalComparer_OrdersNumbersNumerically(string left, string right, int expectedSign)
    {
        var result = NaturalStringComparer.Instance.Compare(left, right);
        Assert.Equal(expectedSign, Math.Sign(result));
    }

    private string Touch(string relativePath)
    {
        var path = Path.Combine(directory, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, []);
        return Path.GetFullPath(path);
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, true);
        }
    }
}
