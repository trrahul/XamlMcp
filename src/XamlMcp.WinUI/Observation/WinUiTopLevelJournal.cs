using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace XamlMcp.WinUI.Observation;

/// <summary>One bounded top-level lifecycle entry identified independently of node ids.</summary>
public sealed record WinUiTopLevelJournalEntry(
    long Version,
    string Kind,
    string Type,
    string? Name,
    DateTimeOffset Timestamp);

/// <summary>Records transient WinUI Window and Popup lifecycle changes.</summary>
public sealed class WinUiTopLevelJournal
{
    private const int RetainedEntries = 512;
    private readonly object _gate = new();
    private readonly Queue<WinUiTopLevelJournalEntry> _entries = new();
    private long _version;

    /// <summary>The latest journal version.</summary>
    public long Version { get { lock (_gate) { return _version; } } }

    /// <summary>Records an explicit top-level transition.</summary>
    public void Record(string kind, string type, string? name)
    {
        lock (_gate)
        {
            _entries.Enqueue(new WinUiTopLevelJournalEntry(
                ++_version, kind, type, name, DateTimeOffset.UtcNow));
            while (_entries.Count > RetainedEntries) { _entries.Dequeue(); }
        }
    }

    /// <summary>Watches one Popup for brief open/close transitions.</summary>
    public IDisposable Watch(Popup popup)
    {
        ArgumentNullException.ThrowIfNull(popup);
        var type = popup.GetType().Name;
        string? Name() => (popup.Child as FrameworkElement)?.Name;
        void OnOpened(object? sender, object args) => Record("popup-opened", type, Name());
        void OnClosed(object? sender, object args) => Record("popup-closed", type, Name());
        popup.Opened += OnOpened;
        popup.Closed += OnClosed;
        return new Subscription(() =>
        {
            popup.Opened -= OnOpened;
            popup.Closed -= OnClosed;
        });
    }

    /// <summary>Watches one Window for activation and close transitions.</summary>
    public IDisposable Watch(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        var type = window.GetType().Name;
        string? Name() => (window.Content as FrameworkElement)?.Name;
        void OnActivated(object sender, WindowActivatedEventArgs args) => Record("window-shown", type, Name());
        void OnClosed(object sender, WindowEventArgs args) => Record("window-hidden", type, Name());
        window.Activated += OnActivated;
        window.Closed += OnClosed;
        return new Subscription(() =>
        {
            window.Activated -= OnActivated;
            window.Closed -= OnClosed;
        });
    }

    /// <summary>Returns capped entries after a baseline while preserving their true total.</summary>
    public (IReadOnlyList<WinUiTopLevelJournalEntry> Entries, int Total) Since(
        long baseline,
        int maxEntries)
    {
        if (maxEntries < 0) { throw new ArgumentOutOfRangeException(nameof(maxEntries)); }
        lock (_gate)
        {
            var total = (int)Math.Min(int.MaxValue, Math.Max(0, _version - baseline));
            return (_entries.Where(entry => entry.Version > baseline).Take(maxEntries).ToArray(), total);
        }
    }

    private sealed class Subscription(Action unsubscribe) : IDisposable
    {
        private int _disposed;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0) { unsubscribe(); }
        }
    }
}
