namespace XamlMcp.Avalonia.Compat;

/// <summary>Snapshot of which Tier-S capabilities resolved, serialized into the GetCapabilities RPC response.</summary>
public sealed record CompatCapabilities(
    string AvaloniaVersion,
    bool RawInput,
    bool StyleDiagnostics,
    IReadOnlyList<string> Failures);
