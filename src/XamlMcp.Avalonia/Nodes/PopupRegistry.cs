using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

namespace XamlMcp.Avalonia.Nodes;

/// <summary>§8.5 popup registry: open popups as extra tree roots (M3) plus the top-level
/// lifecycle journal (M7) — popup open/close and window show/hide events, so a transient
/// popup that opens and closes inside one settle window still reports both transitions.
/// The observation engine only READS the journal; subscription ownership stays here.</summary>
public sealed class PopupRegistry : IDisposable
{
    private const int JournalCapacity = 256;

    private readonly List<WeakReference<Popup>> _popups = new();
    private readonly IDisposable _popupSubscription;
    private readonly IDisposable _windowSubscription;
    private readonly object _journalLock = new();
    private readonly Queue<(long Version, TopLevelJournalEntry Entry)> _journal = new();
    private long _journalVersion;

    /// <summary>Subscribes class-wide to <see cref="Popup.IsOpenProperty"/> (every popup that
    /// opens while this registry is alive) and to window visibility (design §8.5:
    /// <c>WindowBase.IsVisibleProperty.Changed</c> covers windows shown/hidden without
    /// lifetime changes — the property IS <see cref="Visual.IsVisibleProperty"/>; WindowBase
    /// only overrides its default).</summary>
    public PopupRegistry()
    {
        // Class-level subscription rather than per-instance: catches every Popup that ever
        // opens, including ones created after this registry exists, without walking trees.
        _popupSubscription = Popup.IsOpenProperty.Changed.AddClassHandler<Popup>(
            (popup, _) => OnIsOpenChanged(popup));
        _windowSubscription = Visual.IsVisibleProperty.Changed.AddClassHandler<WindowBase>(
            (window, _) => OnWindowVisibilityChanged(window));
    }

    /// <summary>Monotonic journal position; capture before a mutation, pass to
    /// <see cref="JournalSince"/> after the settle window.</summary>
    public long JournalVersion
    {
        get
        {
            lock (_journalLock)
            {
                return _journalVersion;
            }
        }
    }

    /// <summary>Entries recorded after <paramref name="version"/> that are still inside the
    /// bounded ring (older ones fell off — digest category caps make that acceptable).</summary>
    public IReadOnlyList<TopLevelJournalEntry> JournalSince(long version)
    {
        lock (_journalLock)
        {
            List<TopLevelJournalEntry>? entries = null;
            foreach (var (entryVersion, entry) in _journal)
            {
                if (entryVersion > version)
                {
                    (entries ??= new List<TopLevelJournalEntry>()).Add(entry);
                }
            }

            return (IReadOnlyList<TopLevelJournalEntry>?)entries ?? Array.Empty<TopLevelJournalEntry>();
        }
    }

    /// <summary>Walks the given roots' visual trees for popups already open before this
    /// registry existed (e.g. a snapshot taken mid-session).</summary>
    public void Seed(IEnumerable<Visual> roots)
    {
        foreach (var root in roots)
        {
            SeedFrom(root);
        }
    }

    /// <summary>Live view of the top-levels hosting currently-open popups; distinct, and pruned
    /// of dead/closed entries in the same pass. Does not capture top-levels at open time: the
    /// class handler can run before the popup's own open logic materializes its host, so state
    /// is re-read live here instead.</summary>
    public IReadOnlyList<TopLevel> OpenPopupTopLevels()
    {
        var live = new List<WeakReference<Popup>>(_popups.Count);
        var topLevels = new List<TopLevel>();

        foreach (var weakRef in _popups)
        {
            if (!weakRef.TryGetTarget(out var popup) || !popup.IsOpen)
            {
                continue; // collected, or closed since we last looked - drop it
            }

            live.Add(weakRef);

            if (popup.Child is not null
                && TopLevel.GetTopLevel(popup.Child) is { } topLevel
                && !topLevels.Contains(topLevel))
            {
                topLevels.Add(topLevel);
            }
        }

        _popups.Clear();
        _popups.AddRange(live);
        return topLevels;
    }

    /// <summary>Unsubscribes both class handlers; nothing is tracked or journaled afterwards.</summary>
    public void Dispose()
    {
        _popupSubscription.Dispose();
        _windowSubscription.Dispose();
    }

    private void SeedFrom(Visual visual)
    {
        if (visual is Popup { IsOpen: true } popup)
        {
            TrackIfNew(popup);
        }

        foreach (var child in visual.GetVisualChildren())
        {
            SeedFrom(child);
        }
    }

    private void OnIsOpenChanged(Popup popup)
    {
        if (popup.IsOpen)
        {
            TrackIfNew(popup);
        }

        // Journal both transitions; describe the popup's child (the content an assistant can
        // recognize), falling back to the popup itself when it has none.
        var described = (AvaloniaObject?)popup.Child ?? popup;
        Journal(
            popup.IsOpen ? "popup-opened" : "popup-closed",
            described.GetType().Name,
            (described as StyledElement)?.Name);
    }

    private void OnWindowVisibilityChanged(WindowBase window)
    {
        // Popup hosts are PopupRoot (a WindowBase): their lifecycle is already journaled by
        // the IsOpen handler - reporting them here would double-count every popup.
        if (window is PopupRoot)
        {
            return;
        }

        Journal(
            window.IsVisible ? "window-shown" : "window-hidden",
            window.GetType().Name,
            window.Name);
    }

    private void Journal(string kind, string typeName, string? name)
    {
        lock (_journalLock)
        {
            _journal.Enqueue((++_journalVersion, new TopLevelJournalEntry(kind, typeName, name)));
            while (_journal.Count > JournalCapacity)
            {
                _journal.Dequeue();
            }
        }
    }

    private void TrackIfNew(Popup popup)
    {
        foreach (var weakRef in _popups)
        {
            if (weakRef.TryGetTarget(out var existing) && ReferenceEquals(existing, popup))
            {
                return;
            }
        }

        _popups.Add(new WeakReference<Popup>(popup));
    }
}
