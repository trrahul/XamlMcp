using System.Runtime.CompilerServices;
using Avalonia;
using AvaloniaAiInspector.Protocol;
using AvaloniaAiInspector.Protocol.JsonRpc;

namespace AvaloniaAiInspector.Agent.Nodes;

/// <summary>§6: stable per-object ids + per-snapshot weak resolution. Not thread-safe by
/// design — every caller runs inside the serialized UI dispatch (§4).</summary>
public sealed class NodeRegistry
{
    private readonly ConditionalWeakTable<AvaloniaObject, NodeIdBox> _ids = new();
    private readonly Dictionary<int, WeakReference<AvaloniaObject>> _currentSnapshot = new();

    private int _nextNodeId;
    private bool _hasSnapshot;

    /// <summary>The current snapshot id; 0 until the first <see cref="BeginSnapshot"/> call.</summary>
    public long CurrentSnapshotId { get; private set; }

    /// <summary>
    /// Starts a new snapshot: increments <see cref="CurrentSnapshotId"/> and clears the
    /// id→object resolution table. Per-object ids handed out by <see cref="Record"/> remain
    /// stable across snapshots; only their resolvability under the new snapshot id is reset.
    /// </summary>
    public long BeginSnapshot()
    {
        CurrentSnapshotId++;
        _currentSnapshot.Clear();
        _hasSnapshot = true;
        return CurrentSnapshotId;
    }

    /// <summary>
    /// Assigns a stable id to <paramref name="node"/> (or reuses its existing one) and adds it
    /// to the current snapshot's resolution table.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Called before the first <see cref="BeginSnapshot"/> - a programming error, not a wire error.
    /// </exception>
    public int Record(AvaloniaObject node)
    {
        if (!_hasSnapshot)
        {
            throw new InvalidOperationException(
                $"{nameof(NodeRegistry)}.{nameof(Record)} was called before {nameof(BeginSnapshot)}.");
        }

        var box = _ids.GetValue(node, static _ => new NodeIdBox());
        if (box.Id == 0)
        {
            box.Id = ++_nextNodeId;
        }

        _currentSnapshot[box.Id] = new WeakReference<AvaloniaObject>(node);
        return box.Id;
    }

    /// <summary>
    /// Resolves a <see cref="NodeRef"/> against the current snapshot.
    /// </summary>
    /// <exception cref="InspectorRpcException">
    /// <see cref="InspectorErrorCode.StaleSnapshot"/> if <paramref name="nodeRef"/> targets a
    /// snapshot other than <see cref="CurrentSnapshotId"/>; <see cref="InspectorErrorCode.StaleNode"/>
    /// if the id is unknown or its node has been garbage collected.
    /// </exception>
    public AvaloniaObject Resolve(NodeRef nodeRef)
    {
        if (nodeRef.SnapshotId != CurrentSnapshotId)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.StaleSnapshot,
                $"Snapshot {nodeRef.SnapshotId} is not the current snapshot ({CurrentSnapshotId}); re-query.");
        }

        if (!_currentSnapshot.TryGetValue(nodeRef.NodeId, out var weakRef)
            || !weakRef.TryGetTarget(out var node))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.StaleNode,
                $"Node {nodeRef.NodeId} was collected or is not part of snapshot {CurrentSnapshotId}; re-query.");
        }

        return node;
    }

    private sealed class NodeIdBox
    {
        public int Id;
    }
}
