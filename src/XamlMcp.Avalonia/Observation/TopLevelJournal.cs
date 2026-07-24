using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using XamlMcp.Agent.Hosting;
using XamlMcp.Avalonia.Nodes;

namespace XamlMcp.Avalonia.Observation;

/// <summary>Journals top-level (window/popup) lifecycle events, independent of popup-root tracking.</summary>
public sealed class TopLevelJournal : IDisposable
{
    private const int JournalCapacity = 256;

    private readonly VersionedJournal<TopLevelJournalEntry> _journal = new(JournalCapacity);
    private readonly IDisposable _popupSubscription;
    private readonly IDisposable _windowSubscription;

    /// <summary>Subscribes class-wide to popup-open and window-visibility changes.</summary>
    public TopLevelJournal()
    {
        // Class-level subscriptions rather than per-instance: catch every Popup/WindowBase that
        // ever opens or shows, including ones created after this journal exists, without walking
        // trees.
        _popupSubscription = Popup.IsOpenProperty.Changed.AddClassHandler<Popup>(
            (popup, _) => OnIsOpenChanged(popup));
        _windowSubscription = Visual.IsVisibleProperty.Changed.AddClassHandler<WindowBase>(
            (window, _) => OnWindowVisibilityChanged(window));
    }

    /// <summary>Monotonic journal position; capture before mutation, pass to JournalSince after settling.</summary>
    public long JournalVersion => _journal.Version;

    /// <summary>Entries recorded after <paramref name="version"/> that are still inside the bounded ring.</summary>
    public IReadOnlyList<TopLevelJournalEntry> JournalSince(long version)
        => _journal.Since(version, int.MaxValue).Entries;

    /// <summary>Unsubscribes both class handlers; nothing is journaled afterwards.</summary>
    public void Dispose()
    {
        _popupSubscription.Dispose();
        _windowSubscription.Dispose();
    }

    private void OnIsOpenChanged(Popup popup)
    {
        // Journal both transitions; describe the popup's child (the content an assistant can
        // recognize), falling back to the popup itself when it has none.
        var described = (AvaloniaObject?)popup.Child ?? popup;
        _journal.Record(new TopLevelJournalEntry(
            popup.IsOpen ? "popup-opened" : "popup-closed",
            described.GetType().Name,
            (described as StyledElement)?.Name));
    }

    private void OnWindowVisibilityChanged(WindowBase window)
    {
        // Popup hosts are PopupRoot (a WindowBase): their lifecycle is already journaled by
        // the IsOpen handler - reporting them here would double-count every popup.
        if (window is PopupRoot)
        {
            return;
        }

        _journal.Record(new TopLevelJournalEntry(
            window.IsVisible ? "window-shown" : "window-hidden",
            window.GetType().Name,
            window.Name));
    }
}
