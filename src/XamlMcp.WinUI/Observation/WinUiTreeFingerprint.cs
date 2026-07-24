using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.WinUI.Nodes;

namespace XamlMcp.WinUI.Observation;

/// <summary>Bounded reference-keyed WinUI visual-tree fingerprint.</summary>
public sealed class WinUiTreeFingerprint
{
    /// <summary>Maximum nodes captured in one before or after state.</summary>
    public const int MaxNodes = TreeFingerprint.MaxNodes;

    private WinUiTreeFingerprint(
        IReadOnlyDictionary<DependencyObject, DigestNodeFacts> nodes,
        bool truncated)
    {
        Nodes = nodes;
        Truncated = truncated;
    }

    /// <summary>Captured facts keyed by object reference, never snapshot node id.</summary>
    public IReadOnlyDictionary<DependencyObject, DigestNodeFacts> Nodes { get; }

    /// <summary>Whether capture stopped at <see cref="MaxNodes"/>.</summary>
    public bool Truncated { get; }

    /// <summary>Captures every supplied visual root depth-first.</summary>
    public static WinUiTreeFingerprint Capture(IReadOnlyList<DependencyObject> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        var (facts, truncated) = TreeFingerprint.Capture(
            roots,
            Name,
            Children,
            static (node, path, type, name) => new DigestNodeFacts(path, type, name, Properties(node)));
        return new WinUiTreeFingerprint(facts, truncated);
    }

    private static string? Name(DependencyObject node) => (node as FrameworkElement)?.Name;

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
        var peer = WinUiAutomation.TryGetPeer(element);
        if (peer is null) { return; }

        TryAdd<IToggleProvider>(PatternInterface.Toggle, provider =>
            properties.TryAdd("isChecked", provider.ToggleState switch
            {
                ToggleState.On => "true",
                ToggleState.Off => "false",
                _ => null,
            }));
        TryAdd<IValueProvider>(PatternInterface.Value, provider =>
            properties.TryAdd("text", provider.Value));
        TryAdd<IRangeValueProvider>(PatternInterface.RangeValue, provider =>
            properties.TryAdd(
                "value",
                provider.Value.ToString(CultureInfo.InvariantCulture)));
        TryAdd<IExpandCollapseProvider>(PatternInterface.ExpandCollapse, provider =>
            properties.TryAdd(
                "expandCollapseState",
                provider.ExpandCollapseState.ToString()));
        TryAdd<ISelectionItemProvider>(PatternInterface.SelectionItem, provider =>
            properties.TryAdd("isSelected", Bool(provider.IsSelected)));

        void TryAdd<T>(PatternInterface pattern, Action<T> add) where T : class
        {
            try
            {
                if (WinUiAutomation.TryGetProvider<T>(peer, pattern) is { } provider)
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

    // WinUiVisualTree.GetChildren lets VisualTreeHelper exceptions propagate; the fingerprint
    // walk must not abort on one hostile node, so the try/catch lives at this call site.
    private static IReadOnlyList<DependencyObject> Children(DependencyObject node)
    {
        try { return WinUiVisualTree.GetChildren(node); }
        catch (Exception) { return []; }
    }

    private static string Bool(bool value) => value ? "true" : "false";
}
