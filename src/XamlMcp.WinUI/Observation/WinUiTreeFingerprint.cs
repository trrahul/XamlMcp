using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using XamlMcp.WinUI.Nodes;

namespace XamlMcp.WinUI.Observation;

/// <summary>Structural identity and selected public WinUI state for one visual node.</summary>
public sealed record WinUiNodeFacts(
    string Path,
    string Type,
    string? Name,
    IReadOnlyDictionary<string, string?> Properties);

/// <summary>Bounded reference-keyed WinUI visual-tree fingerprint.</summary>
public sealed class WinUiTreeFingerprint
{
    /// <summary>Maximum nodes captured in one before or after state.</summary>
    public const int MaxNodes = 10_000;

    private WinUiTreeFingerprint(
        IReadOnlyDictionary<DependencyObject, WinUiNodeFacts> nodes,
        bool truncated)
    {
        Nodes = nodes;
        Truncated = truncated;
    }

    /// <summary>Captured facts keyed by object reference, never snapshot node id.</summary>
    public IReadOnlyDictionary<DependencyObject, WinUiNodeFacts> Nodes { get; }

    /// <summary>Whether capture stopped at <see cref="MaxNodes"/>.</summary>
    public bool Truncated { get; }

    /// <summary>Captures every supplied visual root depth-first without recursive calls.</summary>
    public static WinUiTreeFingerprint Capture(IReadOnlyList<DependencyObject> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        var nodes = new Dictionary<DependencyObject, WinUiNodeFacts>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<Pending>();
        for (var index = roots.Count - 1; index >= 0; index--)
        {
            stack.Push(new Pending(roots[index], string.Empty, index));
        }
        var truncated = false;
        while (stack.TryPop(out var pending))
        {
            if (nodes.Count >= MaxNodes)
            {
                truncated = true;
                break;
            }
            if (nodes.ContainsKey(pending.Node))
            {
                continue;
            }
            var type = pending.Node.GetType().Name;
            var name = (pending.Node as FrameworkElement)?.Name;
            var path = pending.ParentPath + (string.IsNullOrEmpty(name)
                ? $"/{type}[{pending.SiblingIndex}]"
                : $"/{type}#{name}");
            nodes[pending.Node] = new WinUiNodeFacts(path, type, name, Properties(pending.Node));
            var children = Children(pending.Node);
            for (var index = children.Count - 1; index >= 0; index--)
            {
                stack.Push(new Pending(children[index], path, index));
            }
        }
        return new WinUiTreeFingerprint(nodes, truncated);
    }

    private static IReadOnlyDictionary<string, string?> Properties(DependencyObject node)
    {
        var properties = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (node is UIElement element)
        {
            properties["isVisible"] = Bool(element.Visibility == Visibility.Visible);
            properties["opacity"] = element.Opacity.ToString(CultureInfo.InvariantCulture);
            properties["bounds"] = Bounds(element);
        }
        if (node is Control control)
        {
            properties["isEnabled"] = Bool(control.IsEnabled);
        }
        if (WinUiNodeText.Extract(node) is { } text)
        {
            properties["text"] = text;
        }
        if (node is ToggleButton toggle)
        {
            properties["isChecked"] = toggle.IsChecked switch
            {
                true => "true",
                false => "false",
                null => null,
            };
        }
        if (node is RangeBase range)
        {
            properties["value"] = range.Value.ToString(CultureInfo.InvariantCulture);
        }
        if (node is ComboBox combo)
        {
            properties["isExpanded"] = Bool(combo.IsDropDownOpen);
        }
        if (node is SelectorItem item)
        {
            properties["isSelected"] = Bool(item.IsSelected);
        }
        if (node is FrameworkElement framework)
        {
            AddProviderState(framework, properties);
        }
        return properties;
    }

    private static void AddProviderState(
        FrameworkElement element,
        IDictionary<string, string?> properties)
    {
        AutomationPeer? peer;
        try
        {
            peer = FrameworkElementAutomationPeer.FromElement(element)
                ?? FrameworkElementAutomationPeer.CreatePeerForElement(element);
        }
        catch (Exception)
        {
            return;
        }
        if (peer is null) { return; }

        TryAdd(PatternInterface.Toggle, provider =>
        {
            var state = ((IToggleProvider)provider).ToggleState;
            properties.TryAdd("isChecked", state switch
            {
                ToggleState.On => "true",
                ToggleState.Off => "false",
                _ => null,
            });
        });
        TryAdd(PatternInterface.Value, provider =>
            properties.TryAdd("text", ((IValueProvider)provider).Value));
        TryAdd(PatternInterface.RangeValue, provider =>
            properties.TryAdd(
                "value",
                ((IRangeValueProvider)provider).Value.ToString(CultureInfo.InvariantCulture)));
        TryAdd(PatternInterface.ExpandCollapse, provider =>
            properties.TryAdd(
                "expandCollapseState",
                ((IExpandCollapseProvider)provider).ExpandCollapseState.ToString()));
        TryAdd(PatternInterface.SelectionItem, provider =>
            properties.TryAdd("isSelected", Bool(((ISelectionItemProvider)provider).IsSelected)));

        void TryAdd(PatternInterface pattern, Action<object> add)
        {
            try
            {
                if (peer.GetPattern(pattern) is { } provider)
                {
                    add(provider);
                }
            }
            catch (Exception) { }
        }
    }

    private static string Bounds(UIElement element)
        => element is FrameworkElement framework
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"0,0,{framework.ActualWidth},{framework.ActualHeight}")
            : "0,0,0,0";

    private static IReadOnlyList<DependencyObject> Children(DependencyObject node)
    {
        int count;
        try { count = VisualTreeHelper.GetChildrenCount(node); }
        catch (Exception) { return []; }
        if (count == 0) { return []; }
        var children = new DependencyObject[count];
        for (var index = 0; index < count; index++)
        {
            children[index] = VisualTreeHelper.GetChild(node, index);
        }
        return children;
    }

    private static string Bool(bool value) => value ? "true" : "false";

    private sealed record Pending(DependencyObject Node, string ParentPath, int SiblingIndex);
}
