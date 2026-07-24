namespace XamlMcp.Maui.Platform;

/// <summary>Process-local bounded journal for transient platform window and view events.</summary>
internal sealed class MauiPlatformJournal : IMauiPlatformJournal
{
    private readonly object _gate = new();
    private readonly int _capacity;
    private readonly int _maxPathLength;
    private readonly Queue<MauiPlatformJournalEntry> _entries = new();
    private long _version;

    public MauiPlatformJournal(int capacity = 512, int maxPathLength = 1024)
    {
        if (capacity <= 0) { throw new ArgumentOutOfRangeException(nameof(capacity)); }
        if (maxPathLength <= 0) { throw new ArgumentOutOfRangeException(nameof(maxPathLength)); }
        _capacity = capacity;
        _maxPathLength = maxPathLength;
    }

    public long Version
    {
        get { lock (_gate) { return _version; } }
    }

    public void Record(string kind, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentNullException.ThrowIfNull(path);
        var boundedPath = path.Length <= _maxPathLength ? path : path[.._maxPathLength];
        lock (_gate)
        {
            _entries.Enqueue(new MauiPlatformJournalEntry(++_version, kind, boundedPath));
            while (_entries.Count > _capacity) { _entries.Dequeue(); }
        }
    }

    public MauiPlatformJournalSlice Since(long version, int maxEntries)
    {
        if (version < 0) { throw new ArgumentOutOfRangeException(nameof(version)); }
        if (maxEntries < 0) { throw new ArgumentOutOfRangeException(nameof(maxEntries)); }
        lock (_gate)
        {
            var matching = _entries.Where(entry => entry.Version > version).ToArray();
            return new MauiPlatformJournalSlice(matching.Take(maxEntries).ToArray(), matching.Length);
        }
    }
}
