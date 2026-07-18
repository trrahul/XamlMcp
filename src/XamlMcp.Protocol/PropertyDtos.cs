namespace XamlMcp.Protocol;

/// <summary>Request for the props RPC (design §7.1). Property-style with init defaults so wire
/// params can omit everything except <see cref="Ref"/>.</summary>
public sealed record PropsRequest
{
    /// <summary>The node to enumerate properties for.</summary>
    public NodeRef Ref { get; init; }

    /// <summary>Case-insensitive substring match against each property's <c>Name</c>; null/empty
    /// returns every property.</summary>
    public string? Filter { get; init; }
}

/// <summary>One property row in a props response (design §7.1: identity is owner type + name).</summary>
public sealed record PropertyInfoDto(
    string OwnerType,
    string Name,
    string PropertyType,
    ValueDto Value,
    string Priority,
    bool IsReadOnly);

/// <summary>Result of the props RPC: rows sorted by <see cref="PropertyInfoDto.OwnerType"/> then
/// <see cref="PropertyInfoDto.Name"/> (ordinal) for stable output, plus the node's discoverable
/// automation patterns and command slots (design §8.3).</summary>
public sealed record PropsResult(
    IReadOnlyList<PropertyInfoDto> Properties,
    IReadOnlyList<string> Patterns,
    IReadOnlyList<CommandSlotDto> CommandSlots);

/// <summary>Result of set-prop: the effective value after the write and its new priority,
/// plus the §8.5 observation payload when observe ran. <see cref="EffectiveValue"/> is read
/// immediately after the write, BEFORE the settle window - a style/binding reacting during
/// the settle shows up in <see cref="Digest"/>, not here.</summary>
public sealed record SetPropResult(ValueDto EffectiveValue, string NewPriority,
    ChangeDigestDto? Digest = null, ObservedSnapshotDto? Snapshot = null);

/// <summary>Request for the set-prop RPC (design §7.1). Property-style with init defaults so wire
/// params can omit everything except <see cref="Ref"/>, <see cref="Name"/> and
/// <see cref="Value"/>.</summary>
public sealed record SetPropRequest
{
    /// <summary>The node whose property is being written.</summary>
    public NodeRef Ref { get; init; }

    /// <summary>Owner type short name; required only when <see cref="Name"/> is ambiguous across
    /// several distinct registered properties.</summary>
    public string? Owner { get; init; }

    /// <summary>The property name (ordinal match against <c>AvaloniaProperty.Name</c>).</summary>
    public string Name { get; init; } = "";

    /// <summary>The value to write; <see cref="ValueKind.Unset"/> clears the local value instead
    /// of writing one (restores style/inherited precedence, design §7.1).</summary>
    public ValueDto Value { get; init; } = new(ValueKind.Null, null, null, null, false);

    /// <summary>§8.5 observation options; null means observe with defaults.</summary>
    public ObserveOptionsDto? Observe { get; init; }
}
