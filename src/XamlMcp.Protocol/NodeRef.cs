namespace XamlMcp.Protocol;

/// <summary>Reference to a tree node: snapshot id plus node id; a mismatched snapshot is rejected as stale.</summary>
public readonly record struct NodeRef(long SnapshotId, int NodeId);
