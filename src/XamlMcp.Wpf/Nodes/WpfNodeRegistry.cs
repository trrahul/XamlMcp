using System.Runtime.CompilerServices;
using System.Windows;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Wpf.Nodes;

/// <summary>Stable weak WPF object ids with snapshot-scoped reverse resolution.</summary>
public sealed class WpfNodeRegistry
{
    private readonly ConditionalWeakTable<DependencyObject, NodeIdBox> _ids = new();
    private readonly Dictionary<int, WeakReference<DependencyObject>> _currentSnapshot = new();
    private int _nextNodeId;
    private bool _hasSnapshot;

    /// <summary>The current snapshot id, or zero before the first snapshot.</summary>
    public long CurrentSnapshotId { get; private set; }

    /// <summary>Starts a new snapshot while preserving object-to-id stability.</summary>
    public long BeginSnapshot()
    {
        CurrentSnapshotId++;
        _currentSnapshot.Clear();
        _hasSnapshot = true;
        return CurrentSnapshotId;
    }

    /// <summary>Records a node in the current snapshot and returns its stable id.</summary>
    public int Record(DependencyObject node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!_hasSnapshot)
        {
            throw new InvalidOperationException(
                $"{nameof(Record)} requires {nameof(BeginSnapshot)} first.");
        }

        var box = _ids.GetValue(node, static _ => new NodeIdBox());
        if (box.Id == 0)
        {
            box.Id = ++_nextNodeId;
        }

        _currentSnapshot[box.Id] = new WeakReference<DependencyObject>(node);
        return box.Id;
    }

    /// <summary>Resolves a node against the current snapshot.</summary>
    public DependencyObject Resolve(NodeRef nodeRef)
    {
        if (nodeRef.SnapshotId != CurrentSnapshotId)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.StaleSnapshot,
                $"Snapshot {nodeRef.SnapshotId} is not current ({CurrentSnapshotId}); re-query.");
        }

        if (!_currentSnapshot.TryGetValue(nodeRef.NodeId, out var weak)
            || !weak.TryGetTarget(out var node))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.StaleNode,
                $"Node {nodeRef.NodeId} is unavailable in snapshot {CurrentSnapshotId}; re-query.");
        }

        return node;
    }

    /// <summary>Resolves a node and verifies its expected WPF type.</summary>
    public T Resolve<T>(NodeRef nodeRef) where T : DependencyObject
        => Resolve(nodeRef) is T typed
            ? typed
            : throw new InspectorRpcException(
                InspectorErrorCode.StaleNode,
                $"Node {nodeRef.NodeId} is no longer a {typeof(T).Name}; re-query.");

    private sealed class NodeIdBox
    {
        public int Id;
    }
}
