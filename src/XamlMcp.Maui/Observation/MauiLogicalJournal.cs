using Microsoft.Maui.Controls;
using XamlMcp.Agent.Hosting;

namespace XamlMcp.Maui.Observation;

internal sealed record MauiLogicalJournalEntry(string Kind, string Type, string? Name, DateTimeOffset Timestamp);

/// <summary>Retains brief logical changes that can disappear between two fingerprints.</summary>
internal sealed class MauiLogicalJournal
{
    private readonly VersionedJournal<MauiLogicalJournalEntry> _journal = new();

    public long Version => _journal.Version;

    public void Record(string kind, string type, string? name)
        => _journal.Record(new MauiLogicalJournalEntry(kind, type, name, DateTimeOffset.UtcNow));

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

    public (IReadOnlyList<MauiLogicalJournalEntry> Entries, int Total) Since(long baseline, int maximumEntries)
        => _journal.Since(baseline, maximumEntries);

    private static string? Name(Element element)
        => string.IsNullOrEmpty(element.AutomationId) ? null : element.AutomationId;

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
