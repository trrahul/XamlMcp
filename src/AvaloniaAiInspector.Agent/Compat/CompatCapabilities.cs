namespace AvaloniaAiInspector.Agent.Compat;

/// <summary>
/// Snapshot of which Tier-S capabilities resolved against the loaded Avalonia (design §5.3).
/// Serialized into the GetCapabilities RPC response (M3).
/// </summary>
public sealed record CompatCapabilities(
    string AvaloniaVersion,
    bool RawInput,
    bool StyleDiagnostics,
    IReadOnlyList<string> Failures);
