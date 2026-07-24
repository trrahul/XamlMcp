using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

namespace XamlMcp.Avalonia.Nodes;

/// <summary>Tracks open popups as extra tree roots.</summary>
public sealed class PopupRegistry : IDisposable
{
    private readonly List<WeakReference<Popup>> _popups = new();
    private readonly IDisposable _popupSubscription;

    /// <summary>Subscribes class-wide to popup-open changes.</summary>
    public PopupRegistry()
    {
        // Class-level subscription rather than per-instance: catches every Popup that ever
        // opens, including ones created after this registry exists, without walking trees.
        _popupSubscription = Popup.IsOpenProperty.Changed.AddClassHandler<Popup>(
            (popup, _) => OnIsOpenChanged(popup));
    }

    /// <summary>Walks the given roots for popups already open before this registry existed.</summary>
    public void Seed(IEnumerable<Visual> roots)
    {
        foreach (var root in roots)
        {
            SeedFrom(root);
        }
    }

    /// <summary>Live view of distinct top-levels hosting open popups; dead popups are pruned.</summary>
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

    /// <summary>Unsubscribes the class handler; nothing is tracked afterwards.</summary>
    public void Dispose()
    {
        _popupSubscription.Dispose();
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
