using Microsoft.Maui.Controls;

namespace XamlMcp.Maui.Observation;

internal sealed record MauiLogicalJournalEntry(long Version, string Kind, string Type, string? Name);

/// <summary>Retains brief logical changes that can disappear between two fingerprints.</summary>
internal sealed class MauiLogicalJournal
{
    private const int RetainedEntries = 512;
    private readonly object _gate = new();
    private readonly Queue<MauiLogicalJournalEntry> _entries = new();
    private long _version;

    public long Version { get { lock (_gate) { return _version; } } }

    public void Record(string kind, string type, string? name)
    {
        lock (_gate)
        {
            _entries.Enqueue(new MauiLogicalJournalEntry(++_version, kind, type, name));
            while (_entries.Count > RetainedEntries)
            {
                _entries.Dequeue();
            }
        }
    }

    public IDisposable Watch(IEnumerable<Microsoft.Maui.IVisualTreeElement> nodes)
    {
        var subscriptions = new List<IDisposable>();
        foreach (var node in nodes.OfType<Element>())
        {
            void PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                => Record("property-changed", node.GetType().Name, args.PropertyName);
            void ChildAdded(object? sender, ElementEventArgs args)
                => Record("child-added", args.Element.GetType().Name, Name(args.Element));
            void ChildRemoved(object? sender, ElementEventArgs args)
                => Record("child-removed", args.Element.GetType().Name, Name(args.Element));
            node.PropertyChanged += PropertyChanged;
            node.ChildAdded += ChildAdded;
            node.ChildRemoved += ChildRemoved;
            subscriptions.Add(new Subscription(() =>
            {
                node.PropertyChanged -= PropertyChanged;
                node.ChildAdded -= ChildAdded;
                node.ChildRemoved -= ChildRemoved;
            }));
        }
        return new Subscriptions(subscriptions);
    }

    public (IReadOnlyList<MauiLogicalJournalEntry> Entries, int Total) Since(
        long baseline,
        int maximumEntries)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumEntries);
        lock (_gate)
        {
            var total = (int)Math.Min(int.MaxValue, Math.Max(0, _version - baseline));
            return (
                _entries.Where(entry => entry.Version > baseline).Take(maximumEntries).ToArray(),
                total);
        }
    }

    private static string? Name(Element element)
        => string.IsNullOrEmpty(element.AutomationId) ? null : element.AutomationId;

    private sealed class Subscription(Action unsubscribe) : IDisposable
    {
        private int _disposed;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                unsubscribe();
            }
        }
    }

    private sealed class Subscriptions(IReadOnlyList<IDisposable> subscriptions) : IDisposable
    {
        public void Dispose()
        {
            foreach (var subscription in subscriptions)
            {
                subscription.Dispose();
            }
        }
    }
}
