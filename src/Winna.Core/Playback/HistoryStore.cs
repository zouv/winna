using System.Text.Json;

namespace Winna.Core.Playback;

public sealed class HistoryStore(string path, int capacity = 100)
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };
    private readonly object syncRoot = new();
    private List<HistoryEntry>? entries;

    public IReadOnlyList<HistoryEntry> Entries
    {
        get
        {
            lock (syncRoot)
            {
                return LoadEntries().ToArray();
            }
        }
    }

    public void Record(string source, double positionSeconds, double durationSeconds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        if (!double.IsFinite(positionSeconds) || !double.IsFinite(durationSeconds) || durationSeconds <= 0)
        {
            return;
        }

        lock (syncRoot)
        {
            var items = LoadEntries();
            items.RemoveAll(entry => string.Equals(entry.Source, source, StringComparison.OrdinalIgnoreCase));
            items.Insert(0, new HistoryEntry(
                source,
                Math.Clamp(positionSeconds, 0, durationSeconds),
                durationSeconds,
                DateTimeOffset.UtcNow));
            if (items.Count > capacity)
            {
                items.RemoveRange(capacity, items.Count - capacity);
            }

            SaveEntries(items);
        }
    }

    public HistoryEntry? Find(string source)
    {
        lock (syncRoot)
        {
            return LoadEntries().FirstOrDefault(entry =>
                string.Equals(entry.Source, source, StringComparison.OrdinalIgnoreCase));
        }
    }

    private List<HistoryEntry> LoadEntries()
    {
        if (entries is not null)
        {
            return entries;
        }

        try
        {
            entries = File.Exists(path)
                ? JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(path)) ?? []
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            entries = [];
        }

        return entries;
    }

    private void SaveEntries(List<HistoryEntry> items)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = path + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(items, SerializerOptions));
        File.Move(temporaryPath, path, true);
        entries = items;
    }
}
