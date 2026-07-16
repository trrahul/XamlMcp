namespace AvaloniaAiInspector.Protocol;

/// <summary>Request for the tree RPC (design §7/§8.1). Property-style with init defaults so
/// wire params can omit everything; <see cref="Root"/> null means "all app roots".</summary>
public sealed record TreeRequest
{
    /// <summary>"visual" or "logical".</summary>
    public string Scope { get; init; } = "visual";

    /// <summary>Subtree to scope the walk to; null walks every app root.</summary>
    public NodeRef? Root { get; init; }

    /// <summary>Levels below each root to include; null is unlimited.</summary>
    public int? Depth { get; init; }

    /// <summary>Cap on emitted nodes across the whole walk.</summary>
    public int MaxNodes { get; init; } = 500;
}

/// <summary>One node in a tree or search response (design §7/§8.1).</summary>
public sealed record TreeNodeDto(
    int NodeId,
    string Type,
    string? Name,
    int ChildCount,
    IReadOnlyDictionary<string, string>? KeyProps,
    IReadOnlyList<TreeNodeDto>? Children);

/// <summary>Result of the tree RPC; ids are valid for <paramref name="SnapshotId"/> only.</summary>
public sealed record TreeResult(
    long SnapshotId,
    IReadOnlyList<TreeNodeDto> Roots,
    bool Truncated,
    int TotalNodes);

/// <summary>Result of the search RPC with paging metadata (design §8.1).</summary>
public sealed record SearchResult(
    long SnapshotId,
    IReadOnlyList<TreeNodeDto> Matches,
    int TotalMatches,
    int Offset,
    bool Truncated);
