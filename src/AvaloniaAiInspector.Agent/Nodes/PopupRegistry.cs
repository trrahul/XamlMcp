using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

namespace AvaloniaAiInspector.Agent.Nodes;

/// <summary>§8.5 popup registry, M3 scope: open popups as extra tree roots. The
/// WindowBase.IsVisible subscription and open/close journaling arrive with M7's digests.</summary>
public sealed class PopupRegistry : IDisposable
{
    private readonly List<WeakReference<Popup>> _popups = new();
    private readonly IDisposable _subscription;

    /// <summary>Subscribes to <see cref="Popup.IsOpenProperty"/> class-wide so every popup that
    /// opens while this registry is alive gets tracked.</summary>
    public PopupRegistry()
    {
        // Class-level subscription rather than per-instance: catches every Popup that ever
        // opens, including ones created after this registry exists, without walking trees.
        _subscription = Popup.IsOpenProperty.Changed.AddClassHandler<Popup>(
            (popup, _) => OnIsOpenChanged(popup));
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

    /// <summary>Unsubscribes the class handler; popups opened afterwards are no longer tracked.</summary>
    public void Dispose()
        => _subscription.Dispose();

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
