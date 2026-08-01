namespace XamlMcp.Avalonia.Compat;

/// <summary>Snapshot of which Tier-S capabilities resolved.</summary>
public sealed record CompatCapabilities(
    string AvaloniaVersion,
    bool RawInput,
    bool StyleDiagnostics,
    IReadOnlyList<string> Failures,
    bool BindingDiagnostics = false);
