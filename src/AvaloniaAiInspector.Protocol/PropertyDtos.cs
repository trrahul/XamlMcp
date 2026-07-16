namespace AvaloniaAiInspector.Protocol;

/// <summary>One property row in a props response (design §7.1: identity is owner type + name).</summary>
public sealed record PropertyInfoDto(
    string OwnerType,
    string Name,
    string PropertyType,
    ValueDto Value,
    string Priority,
    bool IsReadOnly);

/// <summary>Result of set-prop: the effective value after the write and its new priority.</summary>
public sealed record SetPropResult(ValueDto EffectiveValue, string NewPriority);
