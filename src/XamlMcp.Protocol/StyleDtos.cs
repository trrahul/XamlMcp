namespace XamlMcp.Protocol;

/// <summary>One property assignment carried by a style frame.</summary>
public sealed record StyleSetterDto(string Property, string? ValueText);

/// <summary>Normalized view of one applied value frame; in fallback, reconstructed from public Styles.</summary>
public sealed record StyleFrameDto(
    string FrameType,
    string? Selector,
    bool IsActive,
    string Priority,
    IReadOnlyList<StyleSetterDto> Setters);

/// <summary>Result of the styles RPC; Degraded true means Frames came from a Styles walk, not the shim.</summary>
public sealed record StylesResult(
    IReadOnlyList<StyleFrameDto> Frames,
    bool Degraded,
    string? DegradationReason);
