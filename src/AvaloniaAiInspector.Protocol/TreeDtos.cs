namespace AvaloniaAiInspector.Protocol;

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
