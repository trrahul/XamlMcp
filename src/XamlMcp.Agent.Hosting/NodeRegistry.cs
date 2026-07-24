using System.Runtime.CompilerServices;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Agent.Hosting;

/// <summary>Stable weak per-object ids with snapshot-scoped reverse resolution, shared by every framework agent.</summary>
public class NodeRegistry<TNode> where TNode : class
{
    private readonly ConditionalWeakTable<TNode, NodeIdBox> _ids = new();
    private readonly Dictionary<int, WeakReference<TNode>> _currentSnapshot = new();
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
    public int Record(TNode node)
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

        _currentSnapshot[box.Id] = new WeakReference<TNode>(node);
        return box.Id;
    }

    /// <summary>Resolves a node against the current snapshot.</summary>
    public TNode Resolve(NodeRef nodeRef)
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

    /// <summary>Resolves a node and verifies its expected derived type.</summary>
    public TDerived Resolve<TDerived>(NodeRef nodeRef) where TDerived : class, TNode
        => Resolve(nodeRef) is TDerived typed
            ? typed
            : throw new InspectorRpcException(
                InspectorErrorCode.StaleNode,
                $"Node {nodeRef.NodeId} is no longer a {typeof(TDerived).Name}; re-query.");

    private sealed class NodeIdBox
    {
        public int Id;
    }
}
