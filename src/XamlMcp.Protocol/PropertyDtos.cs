namespace XamlMcp.Protocol;

/// <summary>Request for the props RPC.</summary>
public sealed record PropsRequest
{
    /// <summary>The node to enumerate properties for.</summary>
    public TargetDto Target { get; init; } = new();

    /// <summary>Resolved UI-thread-only reference; never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public NodeRef Ref { get; init; }

    /// <summary>Case-insensitive substring match against each property's Name; null/empty returns everything.</summary>
    public string? Filter { get; init; }
}

/// <summary>One property row in a props response; identity is owner type + name.</summary>
public sealed record PropertyInfoDto(
    string OwnerType,
    string Name,
    string PropertyType,
    ValueDto Value,
    string Priority,
    bool IsReadOnly);

/// <summary>A privacy-bounded XAML source location for one runtime node.</summary>
public sealed record SourceLocationDto(
    string Source,
    int Line,
    int Column,
    bool PathRedacted);

/// <summary>Result of the props RPC: rows sorted by OwnerType then Name, with patterns and command slots.</summary>
public sealed record PropsResult(
    IReadOnlyList<PropertyInfoDto> Properties,
    IReadOnlyList<string> Patterns,
    IReadOnlyList<CommandSlotDto> CommandSlots,
    SourceLocationDto? SourceLocation = null);

/// <summary>Result of set-prop: value and priority right after the write, before the settle window.</summary>
public sealed record SetPropResult(ValueDto EffectiveValue, string NewPriority,
    ChangeDigestDto? Digest = null, ObservedSnapshotDto? Snapshot = null,
    FailureCursorDto? FailureCursor = null);

/// <summary>Request for the set-prop RPC.</summary>
public sealed record SetPropRequest
{
    /// <summary>The node whose property is being written.</summary>
    public TargetDto Target { get; init; } = new();

    /// <summary>Resolved UI-thread-only reference; never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public NodeRef Ref { get; init; }

    /// <summary>Owner type short name; required only when Name is ambiguous across properties.</summary>
    public string? Owner { get; init; }

    /// <summary>The property name (ordinal match against the attached framework's property system).</summary>
    public string Name { get; init; } = "";

    /// <summary>The value to write; ValueKind.Unset clears the local value according to the framework's property precedence.</summary>
    public ValueDto Value { get; init; } = new(ValueKind.Null, null, null, null, false);

    /// <summary>Observation options; null means observe with defaults.</summary>
    public ObserveOptionsDto? Observe { get; init; }
}
