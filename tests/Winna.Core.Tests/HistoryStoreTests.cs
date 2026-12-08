using Winna.Core.Playback;
using Xunit;

namespace Winna.Core.Tests;

public sealed class HistoryStoreTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "WinnaTests", Guid.NewGuid().ToString("N"));
    private readonly string path;

    public HistoryStoreTests()
    {
        path = Path.Combine(directory, "history.json");
    }

    [Fact]
    public void Record_PersistsAndDeduplicates()
    {
        var store = new HistoryStore(path);
        store.Record(@"C:\media\one.mkv", 10, 100);
        store.Record(@"C:\media\two.mkv", 20, 200);
        store.Record(@"C:\media\one.mkv", 30, 100);

        var loaded = new HistoryStore(path);
        Assert.Equal(2, loaded.Entries.Count);
        Assert.Equal(30, loaded.Find(@"C:\media\one.mkv")!.PositionSeconds);
        Assert.Equal(@"C:\media\one.mkv", loaded.Entries[0].Source);
    }

    [Fact]
    public void Record_HonorsCapacity()
    {
        var store = new HistoryStore(path, capacity: 2);
        store.Record("one", 1, 10);
        store.Record("two", 2, 20);
        store.Record("three", 3, 30);
        Assert.Equal(2, store.Entries.Count);
        Assert.Null(store.Find("one"));
    }

    [Fact]
    public void Record_InvalidProgress_DoesNotWrite()
    {
        var store = new HistoryStore(path);
        store.Record("one", double.NaN, 100);
        store.Record("one", 1, 0);
        Assert.Empty(store.Entries);
        Assert.False(File.Exists(path));
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, true);
        }
    }
}
