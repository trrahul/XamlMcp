using System.Windows;
using System.Windows.Interop;

namespace XamlMcp.Wpf.Nodes;

/// <summary>One bounded top-level lifecycle entry identified independently of node ids.</summary>
public sealed record WpfTopLevelJournalEntry(
    long Version,
    string Kind,
    string Type,
    string? Name,
    DateTimeOffset Timestamp);

/// <summary>Records transient WPF presentation-source and window lifecycle changes.</summary>
public sealed class WpfTopLevelJournal
{
    private const int RetainedEntries = 512;
    private readonly object _gate = new();
    private readonly Queue<WpfTopLevelJournalEntry> _entries = new();
    private long _version;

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

    /// <summary>Records an explicit top-level transition.</summary>
    public void Record(string kind, string type, string? name)
    {
        lock (_gate)
        {
            _entries.Enqueue(new WpfTopLevelJournalEntry(
                ++_version,
                kind,
                type,
                name,
                DateTimeOffset.UtcNow));
            while (_entries.Count > RetainedEntries)
            {
                _entries.Dequeue();
            }
        }
    }

    /// <summary>Watches one input element for presentation-source open/close changes.</summary>
    public IDisposable Watch(IInputElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var type = element.GetType().Name;
        var name = (element as FrameworkElement)?.Name;
        var opened = element is Window ? "window-shown" : "popup-opened";
        var closed = element is Window ? "window-hidden" : "popup-closed";
        SourceChangedEventHandler handler = (_, args) =>
        {
            if (args.OldSource is null && args.NewSource is HwndSource)
            {
                Record(opened, type, name);
            }
            else if (args.OldSource is HwndSource && args.NewSource is null)
            {
                Record(closed, type, name);
            }
        };
        PresentationSource.AddSourceChangedHandler(element, handler);
        return new Subscription(element, handler);
    }

    /// <summary>Returns capped entries after a baseline while preserving their true total.</summary>
    public (IReadOnlyList<WpfTopLevelJournalEntry> Entries, int Total) Since(
        long baseline,
        int maxEntries)
    {
        if (maxEntries < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntries));
        }
        lock (_gate)
        {
            var total = (int)Math.Min(int.MaxValue, Math.Max(0, _version - baseline));
            var entries = _entries
                .Where(entry => entry.Version > baseline)
                .Take(maxEntries)
                .ToArray();
            return (entries, total);
        }
    }

    private sealed class Subscription(IInputElement element, SourceChangedEventHandler handler) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                PresentationSource.RemoveSourceChangedHandler(element, handler);
            }
        }
    }
}
