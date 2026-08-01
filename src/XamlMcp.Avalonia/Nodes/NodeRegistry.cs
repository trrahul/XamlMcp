using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using XamlMcp.Agent.Hosting;

namespace XamlMcp.Avalonia.Nodes;

/// <summary>Stable per-object ids with per-snapshot weak resolution; not thread-safe (UI-dispatch only).</summary>
public sealed class NodeRegistry : NodeRegistry<AvaloniaObject>
{
    /// <inheritdoc />
    protected override object CaptureMetadata(AvaloniaObject node)
        => new ValidationMetadata(
            new WeakReference<AvaloniaObject>(FindTopRoot(node)),
            RecyclableContainerIdentity.Capture(node));

    /// <inheritdoc />
    protected override bool IsValid(AvaloniaObject node, object? metadata)
        => metadata is ValidationMetadata validation
            && validation.TopRoot.TryGetTarget(out var recordedRoot)
            && ReferenceEquals(FindTopRoot(node), recordedRoot)
            && validation.Container.Matches(node);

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
        RecyclableContainerIdentity Container);

    private sealed record RecyclableContainerIdentity(
        bool Tracked,
        object? Scalar,
        WeakReference<object>? Reference)
    {
        public static RecyclableContainerIdentity Capture(AvaloniaObject node)
            => node is ListBoxItem content
                ? FromValue(content.Content)
                : new RecyclableContainerIdentity(false, null, null);

        public bool Matches(AvaloniaObject node)
        {
            if (!Tracked) return true;
            if (node is not ListBoxItem content) return false;
            if (Reference is not null)
            {
                return Reference.TryGetTarget(out var recorded)
                    && ReferenceEquals(recorded, content.Content);
            }
            return Equals(Scalar, content.Content);
        }

        private static RecyclableContainerIdentity FromValue(object? value)
            => value is null or string || value?.GetType().IsValueType == true
                ? new RecyclableContainerIdentity(true, value, null)
                : new RecyclableContainerIdentity(true, null, new WeakReference<object>(value!));
    }
}
