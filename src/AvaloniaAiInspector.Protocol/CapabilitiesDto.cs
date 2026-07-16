namespace AvaloniaAiInspector.Protocol;

/// <summary>Agent self-description with per-tool capability flags (design §5.3).</summary>
public sealed record CapabilitiesDto(
    string Product,
    string ProductVersion,
    string AvaloniaVersion,
    IReadOnlyDictionary<string, bool> Tools);

/// <summary>First call on every connection (design §9): the per-launch token from the discovery file.</summary>
public sealed record AuthenticateRequest(string Token);

/// <summary>Successful authentication response.</summary>
public sealed record AuthenticateResult(CapabilitiesDto Capabilities);
