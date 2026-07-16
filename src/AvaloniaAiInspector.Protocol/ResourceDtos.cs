namespace AvaloniaAiInspector.Protocol;

/// <summary>Request for the resources RPC (design §7 M4). Property-style with init defaults so
/// wire params can omit everything.</summary>
public sealed record ResourcesRequest
{
    /// <summary>The node to scope enumeration to (nearest first, then logical ancestors, then
    /// <c>Application.Current</c>); null scopes to <c>Application.Current</c> only.</summary>
    public NodeRef? Ref { get; init; }

    /// <summary>Cap on emitted resource rows.</summary>
    public int MaxResources { get; init; } = 500;
}

/// <summary>One resource row in a resources response. <see cref="DefinedIn"/> is the declaring
/// element's type short name, or "Application".</summary>
public sealed record ResourceInfoDto(string Key, string DefinedIn, ValueDto Value);

/// <summary>Result of the resources RPC.</summary>
public sealed record ResourcesResult(IReadOnlyList<ResourceInfoDto> Resources, bool Truncated);
