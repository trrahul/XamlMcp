using Microsoft.Maui;
using XamlMcp.Agent.Hosting;

namespace XamlMcp.Maui.Nodes;

/// <summary>
/// Stable weak logical-node ids; all access must run on the serialized MAUI UI dispatcher.
/// Native CollectionView item containers are outside this logical-tree registry.
/// </summary>
public sealed class MauiNodeRegistry : NodeRegistry<IVisualTreeElement>
{
    /// <inheritdoc />
    protected override object CaptureMetadata(IVisualTreeElement node)
        => new WeakReference<IVisualTreeElement>(FindTopRoot(node));

    /// <inheritdoc />
    protected override bool IsValid(IVisualTreeElement node, object? metadata)
        => metadata is WeakReference<IVisualTreeElement> root
            && root.TryGetTarget(out var recordedRoot)
            && ReferenceEquals(FindTopRoot(node), recordedRoot);

    private static IVisualTreeElement FindTopRoot(IVisualTreeElement node)
    {
        var top = node;
        var visited = new HashSet<IVisualTreeElement>(ReferenceEqualityComparer.Instance) { node };
        while (top.GetVisualParent() is { } parent && visited.Add(parent)) top = parent;
        return top;
    }
}
