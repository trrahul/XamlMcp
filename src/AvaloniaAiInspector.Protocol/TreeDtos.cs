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

/// <summary>Request for the search RPC (design §8.1). Non-null criteria AND-combine; at least
/// one must be present. Property-style with init defaults so wire params can omit everything.</summary>
public sealed record SearchRequest
{
    /// <summary>Type name to match per <see cref="TypeMatch"/>; case-insensitive either way.</summary>
    public string? Type { get; init; }

    /// <summary>"exact" or "substring" (default) matching for <see cref="Type"/>.</summary>
    public string TypeMatch { get; init; } = "substring";

    /// <summary>Name to match exactly (ordinal) against the node's <c>StyledElement.Name</c>.</summary>
    public string? Name { get; init; }

    /// <summary>A non-pseudo <c>Classes</c> entry (one not starting with ':'), matched exactly (ordinal).</summary>
    public string? StyleClass { get; init; }

    /// <summary>A pseudo-class <c>Classes</c> entry; a leading ':' is added if missing, then matched
    /// exactly (ordinal) against entries starting with ':'.</summary>
    public string? PseudoClass { get; init; }

    /// <summary>Case-insensitive substring match against the same text extraction the tree RPC uses.</summary>
    public string? Text { get; init; }

    /// <summary>Cap on returned matches (the page); does not limit <see cref="SearchResult.TotalMatches"/>.</summary>
    public int MaxResults { get; init; } = 50;

    /// <summary>Number of matches to skip before the returned page.</summary>
    public int Offset { get; init; }
}

/// <summary>Result of the search RPC with paging metadata (design §8.1).</summary>
public sealed record SearchResult(
    long SnapshotId,
    IReadOnlyList<TreeNodeDto> Matches,
    int TotalMatches,
    int Offset,
    bool Truncated);

/// <summary>Result of the ancestors RPC (design §7): the visual-parent chain of one node,
/// nearest ancestor first, up to and including the root <c>TopLevel</c>. <see cref="SnapshotId"/>
/// echoes the snapshot the query ran against - ancestors are recorded into it, not a new one.</summary>
public sealed record AncestorsResult(
    long SnapshotId,
    IReadOnlyList<TreeNodeDto> Ancestors);
