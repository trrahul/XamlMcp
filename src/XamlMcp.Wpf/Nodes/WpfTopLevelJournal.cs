using System.Windows;
using System.Windows.Interop;
using XamlMcp.Agent.Hosting;

namespace XamlMcp.Wpf.Nodes;

/// <summary>One bounded top-level lifecycle entry identified independently of node ids.</summary>
public sealed record WpfTopLevelJournalEntry(string Kind, string Type, string? Name, DateTimeOffset Timestamp);

/// <summary>Records transient WPF presentation-source and window lifecycle changes.</summary>
public sealed class WpfTopLevelJournal
{
    private readonly VersionedJournal<WpfTopLevelJournalEntry> _journal = new();

    /// <summary>The latest journal version.</summary>
    public long Version => _journal.Version;

    /// <summary>Records an explicit top-level transition.</summary>
    public void Record(string kind, string type, string? name)
        => _journal.Record(new WpfTopLevelJournalEntry(kind, type, name, DateTimeOffset.UtcNow));

    /// <summary>Watches one input element for presentation-source open/close changes.</summary>
    public IDisposable Watch(IInputElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var type = element.GetType().Name;
        var name = element is DependencyObject dependencyObject ? WpfNodeText.Name(dependencyObject) : null;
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
        return new Subscription(() => PresentationSource.RemoveSourceChangedHandler(element, handler));
    }

    /// <summary>Returns capped entries after a baseline while preserving their true total.</summary>
    public (IReadOnlyList<WpfTopLevelJournalEntry> Entries, int Total) Since(long baseline, int maxEntries)
        => _journal.Since(baseline, maxEntries);
}
