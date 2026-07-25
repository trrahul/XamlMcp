using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace XamlMcp.WinUI.Nodes;

internal static class WinUiVisualTree
{
    public static DependencyObject GetTopRoot(DependencyObject node)
    {
        var current = node;
        var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance) { current };
        while (VisualTreeHelper.GetParent(current) is { } parent && visited.Add(parent))
        {
            current = parent;
        }
        return current;
    }

    public static IEnumerable<DependencyObject> EnumerateAncestors(DependencyObject node)
    {
        var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance) { node };
        for (var parent = VisualTreeHelper.GetParent(node);
             parent is not null && visited.Add(parent);
             parent = VisualTreeHelper.GetParent(parent))
        {
            yield return parent;
        }
    }

    // Callers that must not abort on a hostile VisualTreeHelper implementation (e.g. the
    // fingerprint walk) catch around this call themselves; this helper lets exceptions propagate.
    public static IReadOnlyList<DependencyObject> GetChildren(DependencyObject node)
    {
        var count = VisualTreeHelper.GetChildrenCount(node);
        if (count == 0) { return []; }
        var result = new List<DependencyObject>(count);
        var seen = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
        for (var index = 0; index < count; index++)
        {
            var child = VisualTreeHelper.GetChild(node, index);
            if (seen.Add(child))
            {
                result.Add(child);
            }
        }
        return result;
    }
}
