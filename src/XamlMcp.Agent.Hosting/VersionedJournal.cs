namespace XamlMcp.Agent.Hosting;

/// <summary>Shared versioned, bounded ring-buffer journal used by every framework's lifecycle journal.</summary>
public sealed class VersionedJournal<TEntry>
{
    private readonly int _retainedEntries;
    private readonly object _gate = new();
    private readonly Queue<(long Version, TEntry Entry)> _entries = new();
    private long _version;

    /// <summary>Creates a journal retaining at most <paramref name="retainedEntries"/> entries.</summary>
    public VersionedJournal(int retainedEntries = 512)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(retainedEntries);
        _retainedEntries = retainedEntries;
    }

    /// <summary>The latest journal version.</summary>
    public long Version
    {
        get
        {
            lock (_gate)
            {
                return _version;
            }
        }
    }

    /// <summary>Records an entry, stamping it with the next version and dequeueing past capacity.</summary>
    public void Record(TEntry entry)
    {
        lock (_gate)
        {
            _entries.Enqueue((++_version, entry));
            while (_entries.Count > _retainedEntries)
            {
                _entries.Dequeue();
            }
        }
    }

    /// <summary>Returns capped entries after a baseline while preserving their true total.</summary>
    public (IReadOnlyList<TEntry> Entries, int Total) Since(long baseline, int maxEntries)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxEntries);
        lock (_gate)
        {
            var total = (int)Math.Min(int.MaxValue, Math.Max(0, _version - baseline));
            var entries = _entries
                .Where(entry => entry.Version > baseline)
                .Take(maxEntries)
                .Select(entry => entry.Entry)
                .ToArray();
            return (entries, total);
        }
    }
}

/// <summary>Disposable unsubscribe wrapper guarded against double-dispose.</summary>
public sealed class Subscription(Action unsubscribe) : IDisposable
{
    private int _disposed;

    /// <summary>Invokes the unsubscribe action at most once.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            unsubscribe();
        }
    }
}
