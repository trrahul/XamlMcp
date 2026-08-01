namespace XamlMcp.Protocol;

/// <summary>A durable node target: either an exact snapshot pair or a live-tree locator.</summary>
public sealed record TargetDto
{
    /// <summary>Exact target snapshot id; requires <see cref="NodeId"/>.</summary>
    public long? SnapshotId { get; init; }
    /// <summary>Exact target node id; requires <see cref="SnapshotId"/>.</summary>
    public int? NodeId { get; init; }
    /// <summary>Exact automation-id predicate.</summary>
    public string? AutomationId { get; init; }
    /// <summary>Exact framework name predicate.</summary>
    public string? Name { get; init; }
    /// <summary>Case-insensitive exact type-name predicate.</summary>
    public string? Type { get; init; }
    /// <summary>Case-insensitive text substring predicate.</summary>
    public string? Text { get; init; }
    /// <summary>Exact style-class predicate.</summary>
    public string? StyleClass { get; init; }
    /// <summary>Optional ancestor target that scopes locator traversal to its descendants.</summary>
    public TargetDto? Within { get; init; }
    /// <summary>Zero-based match index; omission requires one unique match.</summary>
    public int? Nth { get; init; }
}

/// <summary>Small, bounded locator candidate returned with ambiguous-target.</summary>
public sealed record TargetCandidateDto(
    NodeRef Ref,
    string Type,
    string? Name,
    string? AutomationId,
    string? Text,
    IReadOnlyList<string> StyleClasses,
    TargetDisambiguatorDto? NearestNamedAncestor);

/// <summary>Bounded ancestor metadata suitable for constructing a durable within locator.</summary>
public sealed record TargetDisambiguatorDto(
    string Type,
    string? Name,
    string? AutomationId);

/// <summary>Structured details for an ambiguous locator.</summary>
public sealed record AmbiguousTargetDetails(
    int TotalMatches,
    IReadOnlyList<TargetCandidateDto> Candidates);

/// <summary>Common request shape for operations that need only a target.</summary>
public sealed record TargetRequest
{
    /// <summary>The exact reference or locator to resolve.</summary>
    public TargetDto Target { get; init; } = new();
}
