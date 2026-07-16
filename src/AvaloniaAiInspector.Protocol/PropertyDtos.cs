namespace AvaloniaAiInspector.Protocol;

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
/// <see cref="PropertyInfoDto.Name"/> (ordinal) for stable output.</summary>
public sealed record PropsResult(IReadOnlyList<PropertyInfoDto> Properties);

/// <summary>Result of set-prop: the effective value after the write and its new priority.</summary>
public sealed record SetPropResult(ValueDto EffectiveValue, string NewPriority);
