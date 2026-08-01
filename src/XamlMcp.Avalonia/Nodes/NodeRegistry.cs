using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using XamlMcp.Agent.Hosting;

namespace XamlMcp.Avalonia.Nodes;

/// <summary>Stable weak node ids; all access must run on the serialized Avalonia UI dispatcher.</summary>
public sealed class NodeRegistry : NodeRegistry<AvaloniaObject>
{
    /// <inheritdoc />
    protected override object CaptureMetadata(AvaloniaObject node)
        => new ValidationMetadata(
            new WeakReference<AvaloniaObject>(FindTopRoot(node)),
            CaptureContainerIdentity(node));

    /// <inheritdoc />
    protected override bool IsValid(AvaloniaObject node, object? metadata)
        => metadata is ValidationMetadata validation
            && validation.TopRoot.TryGetTarget(out var recordedRoot)
            && ReferenceEquals(FindTopRoot(node), recordedRoot)
            && MatchesContainerIdentity(node, validation.Container);

    private static AvaloniaObject FindTopRoot(AvaloniaObject node)
    {
        if (node is Visual visual)
        {
            var top = visual;
            while (top.GetVisualParent() is { } parent) top = parent;
            return top;
        }

        if (node is ILogical logical)
        {
            var top = node;
            for (var parent = logical.LogicalParent;
                 parent is AvaloniaObject avaloniaParent;
                 parent = (parent as ILogical)?.LogicalParent)
            {
                top = avaloniaParent;
            }
            return top;
        }

        return node;
    }

    private sealed record ValidationMetadata(
        WeakReference<AvaloniaObject> TopRoot,
        WeakValueIdentity? Container);

    private static WeakValueIdentity? CaptureContainerIdentity(AvaloniaObject node)
        => TryGetContainerValue(node, out var value)
            ? WeakValueIdentity.Capture(value)
            : null;

    private static bool MatchesContainerIdentity(AvaloniaObject node, WeakValueIdentity? identity)
        => identity is null
            || TryGetContainerValue(node, out var value) && identity.Matches(value);

    private static bool TryGetContainerValue(AvaloniaObject node, out object? value)
    {
        switch (node)
        {
            case ListBoxItem item:
                value = item.Content;
                return true;
            case TreeViewItem item:
                value = item.Header;
                return true;
            case StyledElement element when node.GetType().Name == "DataGridRow":
                value = element.DataContext;
                return true;
            default:
                value = null;
                return false;
        }
    }
}
