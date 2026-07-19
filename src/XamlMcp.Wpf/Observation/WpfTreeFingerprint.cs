using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using XamlMcp.Wpf.Nodes;

namespace XamlMcp.Wpf.Observation;

/// <summary>Structural identity and selected public WPF state for one visual node.</summary>
public sealed record WpfNodeFacts(
    string Path,
    string Type,
    string? Name,
    IReadOnlyDictionary<string, string?> Properties);

/// <summary>Bounded reference-keyed WPF visual-tree fingerprint.</summary>
public sealed class WpfTreeFingerprint
{
    /// <summary>Maximum nodes captured in one before or after state.</summary>
    public const int MaxNodes = 10_000;

    private WpfTreeFingerprint(
        IReadOnlyDictionary<DependencyObject, WpfNodeFacts> nodes,
        bool truncated)
    {
        Nodes = nodes;
        Truncated = truncated;
    }

    /// <summary>Captured facts keyed by object reference, never snapshot node id.</summary>
    public IReadOnlyDictionary<DependencyObject, WpfNodeFacts> Nodes { get; }

    /// <summary>Whether capture stopped at <see cref="MaxNodes"/>.</summary>
    public bool Truncated { get; }

    /// <summary>Captures every supplied visual root depth-first.</summary>
    public static WpfTreeFingerprint Capture(IReadOnlyList<DependencyObject> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        var nodes = new Dictionary<DependencyObject, WpfNodeFacts>(
            ReferenceEqualityComparer.Instance);
        var truncated = false;
        for (var index = 0; index < roots.Count; index++)
        {
            Walk(roots[index], "", index, nodes, ref truncated);
        }
        return new WpfTreeFingerprint(nodes, truncated);
    }

    private static void Walk(
        DependencyObject node,
        string parentPath,
        int siblingIndex,
        Dictionary<DependencyObject, WpfNodeFacts> nodes,
        ref bool truncated)
    {
        if (nodes.Count >= MaxNodes)
        {
            truncated = true;
            return;
        }
        if (nodes.ContainsKey(node))
        {
            return;
        }

        var type = node.GetType().Name;
        var name = Name(node);
        var path = parentPath + (string.IsNullOrEmpty(name)
            ? $"/{type}[{siblingIndex}]"
            : $"/{type}#{name}");
        nodes[node] = new WpfNodeFacts(path, type, name, Properties(node));

        var children = Children(node);
        for (var index = 0; index < children.Count; index++)
        {
            Walk(children[index], path, index, nodes, ref truncated);
        }
    }

    private static IReadOnlyDictionary<string, string?> Properties(DependencyObject node)
    {
        var properties = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (node is UIElement element)
        {
            properties["isVisible"] = Bool(element.Visibility == Visibility.Visible);
            properties["isEnabled"] = Bool(element.IsEnabled);
            properties["bounds"] = Bounds(element);
        }
        var text = WpfNodeText.Extract(node);
        if (text is not null)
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
        if (node is Expander expander)
        {
            properties["isExpanded"] = Bool(expander.IsExpanded);
        }
        if (node is ListBoxItem item)
        {
            properties["isSelected"] = Bool(item.IsSelected);
        }
        return properties;
    }

    private static string Bounds(UIElement element)
    {
        var size = element.RenderSize;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"0,0,{size.Width},{size.Height}");
    }

    private static IReadOnlyList<DependencyObject> Children(DependencyObject node)
    {
        if (node is not Visual and not Visual3D)
        {
            return [];
        }
        var count = VisualTreeHelper.GetChildrenCount(node);
        if (count == 0)
        {
            return [];
        }
        var children = new DependencyObject[count];
        for (var index = 0; index < count; index++)
        {
            children[index] = VisualTreeHelper.GetChild(node, index);
        }
        return children;
    }

    private static string? Name(DependencyObject node)
        => node switch
        {
            FrameworkElement element => element.Name,
            FrameworkContentElement content => content.Name,
            _ => null,
        };

    private static string Bool(bool value) => value ? "true" : "false";
}
