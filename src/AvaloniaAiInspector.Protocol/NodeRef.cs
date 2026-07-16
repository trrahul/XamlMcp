namespace AvaloniaAiInspector.Protocol;

/// <summary>
/// Reference to a tree node: the snapshot it was issued in plus its id.
/// Every node-scoped RPC takes one; a mismatched snapshot is rejected as stale (design §6).
/// </summary>
public readonly record struct NodeRef(long SnapshotId, int NodeId);
