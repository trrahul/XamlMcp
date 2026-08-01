using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using XamlMcp.Agent.Hosting;

namespace XamlMcp.Wpf.Nodes;

/// <summary>Stable weak WPF object ids with bounded historical resolution and live-tree validation.</summary>
public sealed class WpfNodeRegistry : NodeRegistry<DependencyObject>
{
    /// <inheritdoc />
    protected override object CaptureMetadata(DependencyObject node)
        => new ValidationMetadata(
            new WeakReference<DependencyObject>(FindTopRoot(node)),
            RecyclableContainerIdentity.Capture(node));

    /// <inheritdoc />
    protected override bool IsValid(DependencyObject node, object? metadata)
        => metadata is ValidationMetadata validation
            && validation.TopRoot.TryGetTarget(out var recordedRoot)
            && ReferenceEquals(FindTopRoot(node), recordedRoot)
            && validation.Container.Matches(node);

    private static DependencyObject FindTopRoot(DependencyObject node)
    {
        var top = node;
        while (GetParent(top) is { } parent) top = parent;
        return top;
    }

    private static DependencyObject? GetParent(DependencyObject node)
        => node switch
        {
            Visual or Visual3D => VisualTreeHelper.GetParent(node),
            ContentElement content => ContentOperations.GetParent(content)
                ?? (content as FrameworkContentElement)?.Parent,
            _ => null,
        };

    private sealed record ValidationMetadata(
        WeakReference<DependencyObject> TopRoot,
        RecyclableContainerIdentity Container);

    private sealed record RecyclableContainerIdentity(
        bool Tracked,
        object? Scalar,
        WeakReference<object>? Reference)
    {
        public static RecyclableContainerIdentity Capture(DependencyObject node)
            => node is ListBoxItem content
                ? FromValue(content.Content)
                : new RecyclableContainerIdentity(false, null, null);

        public bool Matches(DependencyObject node)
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
