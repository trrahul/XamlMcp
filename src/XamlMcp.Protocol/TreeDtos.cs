namespace XamlMcp.Protocol;

/// <summary>Request for the tree RPC; <see cref="Root"/> null means "all app roots".</summary>
public sealed record TreeRequest
{
    /// <summary>Maximum depth that remains safely serializable by the version-1 wire profile.</summary>
    public const int MaximumDepth = 24;

    /// <summary>"visual" or "logical".</summary>
    public string Scope { get; init; } = "visual";

    /// <summary>"raw" (default) or "semantic" for a compact, explicitly incomplete projection.</summary>
    public string Profile { get; init; } = "raw";

    /// <summary>Subtree to scope the walk to; null walks every app root.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public NodeRef? Root { get; init; }

    /// <summary>Durable root target; null walks every app root.</summary>
    public TargetDto? Target { get; init; }

    /// <summary>Levels below each root to include; null uses the wire-safe maximum of 24.</summary>
    public int? Depth { get; init; }

    /// <summary>Cap on emitted nodes across the whole walk.</summary>
    public int MaxNodes { get; init; } = 500;
}

/// <summary>One node in a tree or search response.</summary>
public sealed record TreeNodeDto(
    int NodeId,
    string Type,
    string? Name,
    int ChildCount,
    IReadOnlyDictionary<string, string>? KeyProps,
    IReadOnlyList<TreeNodeDto>? Children,
    int OmittedDescendants = 0);

/// <summary>Result of the tree RPC; ids are valid for <paramref name="SnapshotId"/> only.</summary>
public sealed record TreeResult(
    long SnapshotId,
    IReadOnlyList<TreeNodeDto> Roots,
    bool Truncated,
    int TotalNodes,
    string Profile = "raw",
    int OmittedNodes = 0);

/// <summary>Request for the search RPC; non-null criteria AND-combine and at least one must be present.</summary>
public sealed record SearchRequest
{
    /// <summary>Automation id to match exactly (ordinal).</summary>
    public string? AutomationId { get; init; }
    /// <summary>Type name to match per <see cref="TypeMatch"/>; case-insensitive either way.</summary>
    public string? Type { get; init; }

    /// <summary>"exact" or "substring" (default) matching for <see cref="Type"/>.</summary>
    public string TypeMatch { get; init; } = "substring";

    /// <summary>Name to match exactly (ordinal) against the framework node's name.</summary>
    public string? Name { get; init; }

    /// <summary>A non-pseudo style class, matched exactly (ordinal), when supported by the agent.</summary>
    public string? StyleClass { get; init; }

    /// <summary>A pseudo-class; ':' is added if missing, then matched exactly, when supported by the agent.</summary>
    public string? PseudoClass { get; init; }

    /// <summary>Case-insensitive substring match against the same text extraction the tree RPC uses.</summary>
    public string? Text { get; init; }

    /// <summary>Cap on returned matches (the page); does not limit <see cref="SearchResult.TotalMatches"/>.</summary>
    public int MaxResults { get; init; } = 50;

    /// <summary>Number of matches to skip before the returned page.</summary>
    public int Offset { get; init; }
}

/// <summary>Result of the search RPC with paging metadata.</summary>
public sealed record SearchResult(
    long SnapshotId,
    IReadOnlyList<TreeNodeDto> Matches,
    int TotalMatches,
    int Offset,
    bool Truncated);

/// <summary>Result of the ancestors RPC: the visual-parent chain, nearest first; SnapshotId is unchanged.</summary>
public sealed record AncestorsResult(
    long SnapshotId,
    IReadOnlyList<TreeNodeDto> Ancestors);
