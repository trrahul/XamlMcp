using XamlMcp.Maui.Platform;

namespace XamlMcp.Maui.Platforms.Windows;

/// <summary>Process-local bounded journal for transient WinUI window and platform-view events.</summary>
internal sealed class WindowsMauiPlatformJournal : IMauiPlatformJournal
{
    private const int DefaultCapacity = 512;
    private const int MaxPathLength = 1024;
    private readonly object _gate = new();
    private readonly int _capacity;
    private readonly Queue<MauiPlatformJournalEntry> _entries = new();
    private long _version;

    public WindowsMauiPlatformJournal(int capacity = DefaultCapacity)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity));
        }
        _capacity = capacity;
    }

    public long Version
    {
        get { lock (_gate) { return _version; } }
    }

    public void Record(string kind, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentNullException.ThrowIfNull(path);
        var boundedPath = path.Length <= MaxPathLength ? path : path[..MaxPathLength];
        lock (_gate)
        {
            var entry = new MauiPlatformJournalEntry(++_version, kind, boundedPath);
            _entries.Enqueue(entry);
            while (_entries.Count > _capacity)
            {
                _entries.Dequeue();
            }
        }
    }

    public MauiPlatformJournalSlice Since(long version, int maxEntries)
    {
        if (version < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(version));
        }
        if (maxEntries <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntries));
        }
        lock (_gate)
        {
            var matching = _entries.Where(entry => entry.Version > version).ToArray();
            return new MauiPlatformJournalSlice(matching.Take(maxEntries).ToArray(), matching.Length);
        }
    }
}
