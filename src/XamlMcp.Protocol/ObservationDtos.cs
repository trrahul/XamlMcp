namespace XamlMcp.Protocol;

/// <summary>Options for the observe cycle; an omitted observe param means observe with these defaults.</summary>
public sealed record ObserveOptionsDto
{
    /// <summary>False skips the fingerprint/settle/diff cycle entirely.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Quiet period before the second fingerprint; clamped server-side to 0..5000 ms.</summary>
    public int SettleMs { get; init; } = ProtocolObserveRules.DefaultSettleMs;

    /// <summary>none | targetSubtree | window; opt-in snapshot with a NEW snapshotId invalidating prior refs.</summary>
    public string Snapshot { get; init; } = ProtocolObserveRules.DefaultSnapshot;

    /// <summary>Per-window pixel hash via the render path; differences show up in RenderChanged.</summary>
    public bool PixelHash { get; init; }
}

/// <summary>A node identified structurally (path + type + name), never by node id.</summary>
public sealed record DigestNodeDto(string Path, string Type, string? Name);

/// <summary>One observed property transition on a node present in both fingerprints.</summary>
public sealed record DigestPropertyChangeDto(
    DigestNodeDto Node, string Property, string? OldValue, string? NewValue);

/// <summary>A top-level lifecycle event (popup-opened/closed, window-shown/hidden); brief ones still report.</summary>
public sealed record DigestTopLevelChangeDto(string Kind, string Type, string? Name);

/// <summary>The change digest: lists are capped per category; *Total counts carry real magnitudes.</summary>
public sealed record ChangeDigestDto(
    IReadOnlyList<DigestNodeDto> NodesAdded, int NodesAddedTotal,
    IReadOnlyList<DigestNodeDto> NodesRemoved, int NodesRemovedTotal,
    IReadOnlyList<DigestPropertyChangeDto> PropertyChanges, int PropertyChangesTotal,
    IReadOnlyList<DigestTopLevelChangeDto> TopLevelChanges, int TopLevelChangesTotal,
    IReadOnlyList<string>? RenderChanged,
    int SettleMs,
    string Attribution,
    bool Truncated = false);

/// <summary>The opt-in scoped snapshot: a fresh depth-limited tree with a NEW snapshotId.</summary>
public sealed record ObservedSnapshotDto(TreeResult Tree);
