namespace XamlMcp.Protocol;

/// <summary>Options for the §8.5 observe cycle on mutating tools. An omitted <c>observe</c>
/// param means observe with these defaults; <see cref="Enabled"/> false skips observation.</summary>
public sealed record ObserveOptionsDto
{
    /// <summary>False skips the fingerprint/settle/diff cycle entirely.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Quiet period after the mutation before the second fingerprint; clamped
    /// server-side to 0..5000 ms.</summary>
    public int SettleMs { get; init; } = 250;

    /// <summary><c>none</c> | <c>targetSubtree</c> | <c>window</c> — opt-in scoped snapshot
    /// carrying a NEW snapshotId (§6 rules: it invalidates all prior refs).</summary>
    public string Snapshot { get; init; } = "none";

    /// <summary>Per-window pixel hash via the §8.4 render path; differences are reported as
    /// <see cref="ChangeDigestDto.RenderChanged"/>.</summary>
    public bool PixelHash { get; init; }
}

/// <summary>A node identified structurally (path + type + name) — never by node id, which
/// would be stale by the time the digest is read (design §8.5).</summary>
public sealed record DigestNodeDto(string Path, string Type, string? Name);

/// <summary>One observed property transition on a node present in both fingerprints.</summary>
public sealed record DigestPropertyChangeDto(
    DigestNodeDto Node, string Property, string? OldValue, string? NewValue);

/// <summary>A top-level lifecycle event (<c>popup-opened</c> | <c>popup-closed</c> |
/// <c>window-shown</c> | <c>window-hidden</c>), journal-sourced so an open+close inside one
/// settle window still reports (design §8.5).</summary>
public sealed record DigestTopLevelChangeDto(string Kind, string Type, string? Name);

/// <summary>The §8.5 change digest. Lists are capped (first N per category); the *Total
/// counts carry the real magnitudes so virtualized churn cannot flood the response. When
/// <see cref="Truncated"/> is true a fingerprint hit its node ceiling and added/removed
/// reporting is incomplete near the boundary.</summary>
public sealed record ChangeDigestDto(
    IReadOnlyList<DigestNodeDto> NodesAdded, int NodesAddedTotal,
    IReadOnlyList<DigestNodeDto> NodesRemoved, int NodesRemovedTotal,
    IReadOnlyList<DigestPropertyChangeDto> PropertyChanges, int PropertyChangesTotal,
    IReadOnlyList<DigestTopLevelChangeDto> TopLevelChanges, int TopLevelChangesTotal,
    IReadOnlyList<string>? RenderChanged,
    int SettleMs,
    string Attribution,
    bool Truncated = false);

/// <summary>The opt-in scoped snapshot: a fresh depth-limited tree with a NEW snapshotId
/// (design §8.5 — one round-trip gives both "what changed" and usable node ids).</summary>
public sealed record ObservedSnapshotDto(TreeResult Tree);
