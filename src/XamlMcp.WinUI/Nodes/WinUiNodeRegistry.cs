using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.WinUI.Nodes;

/// <summary>Stable weak WinUI object ids with snapshot- and XamlRoot-scoped resolution.</summary>
public sealed class WinUiNodeRegistry : NodeRegistry<DependencyObject>
{
    private readonly DispatcherQueue _queue;

    /// <summary>Creates a node registry for one WinUI session queue.</summary>
    public WinUiNodeRegistry(DispatcherQueue queue)
    {
        _queue = queue ?? throw new ArgumentNullException(nameof(queue));
    }

    /// <inheritdoc />
    protected override void VerifyAccess()
    {
        if (!_queue.HasThreadAccess)
        {
            throw new InvalidOperationException("WinUI node operations require the owning DispatcherQueue.");
        }
    }

    /// <inheritdoc />
    protected override object CaptureMetadata(DependencyObject node)
    {
        var xamlRoot = FindXamlRoot(node);
        if (xamlRoot is null)
        {
            throw Stale("The WinUI node is detached from a live XamlRoot.");
        }
        if (!ReferenceEquals(node.DispatcherQueue, _queue))
        {
            throw Stale("The WinUI node belongs to another DispatcherQueue.");
        }

        return new ValidationMetadata(
            new WeakReference<XamlRoot>(xamlRoot),
            new WeakReference<DependencyObject>(FindTopRoot(node)),
            CaptureContainerIdentity(node));
    }

    /// <inheritdoc />
    protected override bool IsValid(DependencyObject node, object? metadata)
    {
        return metadata is ValidationMetadata validation
            && validation.XamlRoot.TryGetTarget(out var recordedXamlRoot)
            && validation.TopRoot.TryGetTarget(out var recordedTopRoot)
            && MatchesRecordedContext(node, recordedXamlRoot, recordedTopRoot, _queue)
            && MatchesContainerIdentity(node, validation.Container);
    }

    internal static bool MatchesRecordedContext(
        DependencyObject node,
        XamlRoot recordedXamlRoot,
        DependencyObject recordedTopRoot,
        DispatcherQueue owningQueue)
        => FindXamlRoot(node) is { } currentRoot
            && ReferenceEquals(currentRoot, recordedXamlRoot)
            && ReferenceEquals(FindTopRoot(node), recordedTopRoot)
            && ReferenceEquals(node.DispatcherQueue, owningQueue);

    private static XamlRoot? FindXamlRoot(DependencyObject node)
    {
        if (node is UIElement { XamlRoot: { } selfRoot }) { return selfRoot; }
        foreach (var ancestor in WinUiVisualTree.EnumerateAncestors(node))
        {
            if (ancestor is UIElement { XamlRoot: { } xamlRoot }) { return xamlRoot; }
        }
        return null;
    }

    private static DependencyObject FindTopRoot(DependencyObject node) => WinUiVisualTree.GetTopRoot(node);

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
            case SelectorItem item:
                value = item.Content;
                return true;
            default:
                value = null;
                return false;
        }
    }

    private static InspectorRpcException Stale(string message)
        => new(InspectorErrorCode.StaleNode, message);

    private sealed record ValidationMetadata(
        WeakReference<XamlRoot> XamlRoot,
        WeakReference<DependencyObject> TopRoot,
        WeakValueIdentity? Container);
}
