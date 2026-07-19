using System.Runtime.CompilerServices;
using Microsoft.Maui;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Maui.Nodes;

/// <summary>Stable weak logical-node ids with snapshot-scoped reverse resolution.</summary>
public sealed class MauiNodeRegistry
{
    private readonly ConditionalWeakTable<IVisualTreeElement, NodeIdBox> _ids = new();
    private readonly Dictionary<int, WeakReference<IVisualTreeElement>> _currentSnapshot = new();
    private int _nextNodeId;
    private bool _hasSnapshot;

    /// <summary>The current snapshot id, or zero before the first snapshot.</summary>
    public long CurrentSnapshotId { get; private set; }

    /// <summary>Starts a snapshot while preserving logical object-to-id stability.</summary>
    public long BeginSnapshot()
    {
        CurrentSnapshotId++;
        _currentSnapshot.Clear();
        _hasSnapshot = true;
        return CurrentSnapshotId;
    }

    /// <summary>Records a logical node in the current snapshot.</summary>
    public int Record(IVisualTreeElement node)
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

        _currentSnapshot[box.Id] = new WeakReference<IVisualTreeElement>(node);
        return box.Id;
    }

    /// <summary>Resolves a logical node against the current snapshot.</summary>
    public IVisualTreeElement Resolve(NodeRef nodeRef)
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

    /// <summary>Resolves a logical node and verifies its expected type.</summary>
    public T Resolve<T>(NodeRef nodeRef) where T : class, IVisualTreeElement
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
