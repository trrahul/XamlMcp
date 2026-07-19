using System.Runtime.CompilerServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.WinUI.Nodes;

/// <summary>Stable weak WinUI object ids with snapshot- and XamlRoot-scoped resolution.</summary>
public sealed class WinUiNodeRegistry
{
    private readonly DispatcherQueue _queue;
    private readonly ConditionalWeakTable<DependencyObject, NodeIdBox> _ids = new();
    private readonly Dictionary<int, Entry> _currentSnapshot = [];
    private int _nextNodeId;
    private bool _hasSnapshot;

    /// <summary>Creates a node registry for one WinUI session queue.</summary>
    public WinUiNodeRegistry(DispatcherQueue queue)
    {
        _queue = queue ?? throw new ArgumentNullException(nameof(queue));
    }

    /// <summary>The current snapshot id, or zero before the first snapshot.</summary>
    public long CurrentSnapshotId { get; private set; }

    /// <summary>Starts a new snapshot while preserving object-to-id stability.</summary>
    public long BeginSnapshot()
    {
        VerifyAccess();
        CurrentSnapshotId++;
        _currentSnapshot.Clear();
        _hasSnapshot = true;
        return CurrentSnapshotId;
    }

    /// <summary>Records a live UIElement in the current snapshot.</summary>
    public int Record(DependencyObject node)
    {
        ArgumentNullException.ThrowIfNull(node);
        VerifyAccess();
        if (!_hasSnapshot)
        {
            throw new InvalidOperationException(
                $"{nameof(Record)} requires {nameof(BeginSnapshot)} first.");
        }
        var xamlRoot = FindXamlRoot(node);
        if (xamlRoot is null)
        {
            throw Stale("The WinUI node is detached from a live XamlRoot.");
        }
        if (!ReferenceEquals(node.DispatcherQueue, _queue))
        {
            throw Stale("The WinUI node belongs to another DispatcherQueue.");
        }

        var box = _ids.GetValue(node, static _ => new NodeIdBox());
        if (box.Id == 0)
        {
            box.Id = ++_nextNodeId;
        }

        _currentSnapshot[box.Id] = new Entry(
            new WeakReference<DependencyObject>(node),
            new WeakReference<XamlRoot>(xamlRoot),
            new WeakReference<DependencyObject>(FindTopRoot(node)));
        return box.Id;
    }

    /// <summary>Resolves a live node against the current snapshot and original XamlRoot.</summary>
    public DependencyObject Resolve(NodeRef nodeRef)
    {
        VerifyAccess();
        if (nodeRef.SnapshotId != CurrentSnapshotId)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.StaleSnapshot,
                $"Snapshot {nodeRef.SnapshotId} is not current ({CurrentSnapshotId}); re-query.");
        }
        if (!_currentSnapshot.TryGetValue(nodeRef.NodeId, out var entry)
            || !entry.Node.TryGetTarget(out var node)
            || FindXamlRoot(node) is not { } currentRoot
            || !entry.XamlRoot.TryGetTarget(out var recordedXamlRoot)
            || !ReferenceEquals(currentRoot, recordedXamlRoot)
            || !entry.TopRoot.TryGetTarget(out var recordedTopRoot)
            || !ReferenceEquals(FindTopRoot(node), recordedTopRoot)
            || !ReferenceEquals(node.DispatcherQueue, _queue))
        {
            throw Stale(
                $"Node {nodeRef.NodeId} is unavailable in snapshot {CurrentSnapshotId}; re-query.");
        }

        return node;
    }

    /// <summary>Resolves a node and verifies its expected WinUI type.</summary>
    public T Resolve<T>(NodeRef nodeRef) where T : DependencyObject
        => Resolve(nodeRef) is T typed
            ? typed
            : throw Stale(
                $"Node {nodeRef.NodeId} is no longer a {typeof(T).Name}; re-query.");

    private void VerifyAccess()
    {
        if (!_queue.HasThreadAccess)
        {
            throw new InvalidOperationException("WinUI node operations require the owning DispatcherQueue.");
        }
    }

    private static XamlRoot? FindXamlRoot(DependencyObject node)
    {
        var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
        for (var current = node; current is not null && visited.Add(current); current = VisualTreeHelper.GetParent(current))
        {
            if (current is UIElement { XamlRoot: { } xamlRoot })
            {
                return xamlRoot;
            }
        }
        return null;
    }

    private static DependencyObject FindTopRoot(DependencyObject node)
    {
        var current = node;
        var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance) { current };
        while (VisualTreeHelper.GetParent(current) is { } parent && visited.Add(parent))
        {
            current = parent;
        }
        return current;
    }

    private static InspectorRpcException Stale(string message)
        => new(InspectorErrorCode.StaleNode, message);

    private sealed class NodeIdBox
    {
        public int Id;
    }

    private sealed record Entry(
        WeakReference<DependencyObject> Node,
        WeakReference<XamlRoot> XamlRoot,
        WeakReference<DependencyObject> TopRoot);
}
