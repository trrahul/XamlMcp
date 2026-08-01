namespace XamlMcp.Protocol;

/// <summary>Request for the resources RPC.</summary>
public sealed record ResourcesRequest
{
    /// <summary>Scope: nearest framework resource scopes, then application resources; null scopes to the app only.</summary>
    public TargetDto? Target { get; init; }

    /// <summary>Resolved UI-thread-only reference; never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public NodeRef? Ref { get; init; }

    /// <summary>Cap on emitted resource rows.</summary>
    public int MaxResources { get; init; } = 500;
}

/// <summary>One resource row; DefinedIn is the declaring element's type short name, or "Application".</summary>
public sealed record ResourceInfoDto(string Key, string DefinedIn, ValueDto Value);

/// <summary>Result of the resources RPC.</summary>
public sealed record ResourcesResult(IReadOnlyList<ResourceInfoDto> Resources, bool Truncated);
