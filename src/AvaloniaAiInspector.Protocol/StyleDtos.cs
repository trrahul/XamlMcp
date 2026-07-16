namespace AvaloniaAiInspector.Protocol;

/// <summary>One property assignment carried by a style frame (design §5.3/§8.2).</summary>
public sealed record StyleSetterDto(string Property, string? ValueText);

/// <summary>Normalized view of one applied value frame (local value, theme, style, template) -
/// the wire shape of <c>AvaloniaAiInspector.Agent.Compat.StyleFrameInfo</c>, or (in the degraded
/// fallback) a best-effort reconstruction from public <c>Styles</c> collections.</summary>
public sealed record StyleFrameDto(
    string FrameType,
    string? Selector,
    bool IsActive,
    string Priority,
    IReadOnlyList<StyleSetterDto> Setters);

/// <summary>Result of the styles RPC (design §8.2). <see cref="Degraded"/> is true when the
/// Tier-S applied-frames shim did not resolve and <see cref="Frames"/> instead came from a
/// best-effort walk of public <c>Styles</c> collections (frame identity/activation are
/// unknowable in that path) - <see cref="DegradationReason"/> is the shim's failure reason.</summary>
public sealed record StylesResult(
    IReadOnlyList<StyleFrameDto> Frames,
    bool Degraded,
    string? DegradationReason);
