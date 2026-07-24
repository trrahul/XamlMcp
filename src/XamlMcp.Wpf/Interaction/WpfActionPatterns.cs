using System.Collections.Frozen;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace XamlMcp.Wpf.Interaction;

/// <summary>Single source of truth for WPF action discovery and dispatch names.</summary>
internal static class WpfActionPatterns
{
    public const string Invoke = "invoke";
    public const string Toggle = "toggle";
    public const string Value = "value";
    public const string RangeValue = "rangeValue";
    public const string Expand = "expand";
    public const string Collapse = "collapse";
    public const string Select = "select";
    public const string AddToSelection = "addToSelection";
    public const string RemoveFromSelection = "removeFromSelection";
    public const string Scroll = "scroll";
    public const string Command = "command";

    private static readonly (PatternInterface Pattern, string[] Verbs)[] s_providerVerbs =
    [
        (PatternInterface.Invoke, [Invoke]),
        (PatternInterface.Toggle, [Toggle]),
        (PatternInterface.Value, [Value]),
        (PatternInterface.RangeValue, [RangeValue]),
        (PatternInterface.ExpandCollapse, [Expand, Collapse]),
        (PatternInterface.SelectionItem, [Select, AddToSelection, RemoveFromSelection]),
        (PatternInterface.Scroll, [Scroll]),
    ];

    internal static readonly FrozenSet<string> DispatchableVerbs =
        s_providerVerbs.SelectMany(entry => entry.Verbs).ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Returns the public peer patterns that dispatch can execute.</summary>
    public static IReadOnlyList<string> Discover(DependencyObject element, bool hasCommandSlot)
    {
        var peer = CreatePeer(element);
        var result = new List<string>();
        if (peer is not null)
        {
            foreach (var (pattern, verbs) in s_providerVerbs)
            {
                try
                {
                    if (peer.GetPattern(pattern) is not null)
                    {
                        result.AddRange(verbs);
                    }
                }
                catch (Exception)
                {
                    // Third-party peers must not abort props enumeration.
                }
            }
        }
        if (hasCommandSlot)
        {
            result.Add(Command);
        }
        return result;
    }

    /// <summary>Creates the actionable public peer for either visual or content nodes.</summary>
    internal static AutomationPeer? CreatePeer(DependencyObject element)
    {
        if (element is DataGridCell { DataContext: { } cellItem, Column: { } column })
        {
            return new DataGridCellItemAutomationPeer(cellItem, column);
        }
        var peer = element switch
        {
            UIElement ui => UIElementAutomationPeer.CreatePeerForElement(ui),
            ContentElement content => ContentElementAutomationPeer.CreatePeerForElement(content),
            _ => null,
        };
        if (peer is null || peer.EventsSource is not null || element is not UIElement uiElement)
        {
            return peer?.EventsSource ?? peer;
        }

        // Selector items and Calendar buttons expose wrapper peers. Their owning container peer
        // creates the actionable item peer and assigns it to the wrapper's EventsSource.
        if (ItemsControl.ItemsControlFromItemContainer(uiElement) is { } itemsControl)
        {
            var item = itemsControl.ItemContainerGenerator.ItemFromContainer(uiElement);
            var children = UIElementAutomationPeer.CreatePeerForElement(itemsControl)?.GetChildren();
            if (peer.EventsSource is not null)
            {
                return peer.EventsSource;
            }
            var itemPeers = children?.OfType<ItemAutomationPeer>()
                .Where(candidate => ReferenceEquals(candidate.Item, item))
                .ToArray();
            if (itemPeers is { Length: 1 })
            {
                return itemPeers[0];
            }
        }

        for (DependencyObject? ancestor = VisualTreeHelper.GetParent(uiElement);
             ancestor is not null;
             ancestor = ancestor is Visual or Visual3D
                 ? VisualTreeHelper.GetParent(ancestor)
                 : null)
        {
            if (ancestor is UIElement ancestorElement)
            {
                _ = UIElementAutomationPeer.CreatePeerForElement(ancestorElement)?.GetChildren();
                if (peer.EventsSource is not null)
                {
                    return peer.EventsSource;
                }
            }
        }

        return peer;
    }
}
