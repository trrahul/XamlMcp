using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using XamlMcp.Agent.Hosting;

namespace XamlMcp.Wpf.Nodes;

/// <summary>
/// Stable weak WPF object ids; all access must run on the serialized owning WPF dispatcher.
/// </summary>
public sealed class WpfNodeRegistry : NodeRegistry<DependencyObject>
{
    /// <inheritdoc />
    protected override object CaptureMetadata(DependencyObject node)
        => new ValidationMetadata(
            new WeakReference<DependencyObject>(FindTopRoot(node)),
            CaptureContainerIdentity(node));

    /// <inheritdoc />
    protected override bool IsValid(DependencyObject node, object? metadata)
        => metadata is ValidationMetadata validation
            && validation.TopRoot.TryGetTarget(out var recordedRoot)
            && ReferenceEquals(FindTopRoot(node), recordedRoot)
            && MatchesContainerIdentity(node, validation.Container);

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
        WeakValueIdentity? Container);

    private static WeakValueIdentity? CaptureContainerIdentity(DependencyObject node)
        => TryGetContainerValue(node, out var value)
            ? WeakValueIdentity.Capture(value)
            : null;

    private static bool MatchesContainerIdentity(DependencyObject node, WeakValueIdentity? identity)
        => identity is null
            || TryGetContainerValue(node, out var value) && identity.Matches(value);

    private static bool TryGetContainerValue(DependencyObject node, out object? value)
    {
        switch (node)
        {
            case ListBoxItem item:
                value = item.Content;
                return true;
            case TreeViewItem item:
                value = item.Header;
                return true;
            case DataGridRow row:
                value = row.Item;
                return true;
            default:
                value = null;
                return false;
        }
    }
}
