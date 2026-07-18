using System.Runtime.CompilerServices;
using Avalonia;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Nodes;

/// <summary>Stable per-object ids with per-snapshot weak resolution; not thread-safe (UI-dispatch only).</summary>
public sealed class NodeRegistry
{
    private readonly ConditionalWeakTable<AvaloniaObject, NodeIdBox> _ids = new();
    private readonly Dictionary<int, WeakReference<AvaloniaObject>> _currentSnapshot = new();

    private int _nextNodeId;
    private bool _hasSnapshot;

    /// <summary>The current snapshot id; 0 until the first <see cref="BeginSnapshot"/> call.</summary>
    public long CurrentSnapshotId { get; private set; }

    /// <summary>Starts a new snapshot; ids assigned by Record stay stable across snapshots.</summary>
    public long BeginSnapshot()
    {
        CurrentSnapshotId++;
        _currentSnapshot.Clear();
        _hasSnapshot = true;
        return CurrentSnapshotId;
    }

    /// <summary>Assigns node a stable id (or reuses one) and records it in the current snapshot.</summary>
    /// <exception cref="InvalidOperationException">Called before the first BeginSnapshot.</exception>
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

    /// <summary>Resolves a <see cref="NodeRef"/> against the current snapshot.</summary>
    /// <exception cref="InspectorRpcException">Stale snapshot or unresolvable node.</exception>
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
