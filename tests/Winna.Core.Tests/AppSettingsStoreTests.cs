using Winna.Core.Settings;
using Xunit;

namespace Winna.Core.Tests;

public sealed class AppSettingsStoreTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "WinnaTests", Guid.NewGuid().ToString("N"));
    private readonly string path;

    public AppSettingsStoreTests()
    {
        path = Path.Combine(directory, "settings.json");
    }

    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        var store = new AppSettingsStore(path);
        var settings = store.Load();
        Assert.Equal(100, settings.Volume);
        Assert.Equal(1, settings.PlaybackSpeed);
        Assert.True(settings.ResumePlayback);
        Assert.True(settings.AutoLoadSiblingVideos);
        Assert.True(settings.AutoPlayNext);
    }

    [Fact]
    public void SaveAndLoad_RoundTripsSettings()
    {
        var store = new AppSettingsStore(path);
        store.Save(new AppSettings { Volume = 42, PlaybackSpeed = 1.5, PlaylistVisible = false });
        var settings = store.Load();
        Assert.Equal(42, settings.Volume);
        Assert.Equal(1.5, settings.PlaybackSpeed);
        Assert.False(settings.PlaylistVisible);
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void Load_MalformedJson_ReturnsDefaults()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(path, "not-json");
        Assert.Equal(100, new AppSettingsStore(path).Load().Volume);
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, true);
        }
    }
}
