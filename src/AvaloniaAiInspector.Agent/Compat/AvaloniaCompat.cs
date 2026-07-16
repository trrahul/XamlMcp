using Avalonia;

namespace AvaloniaAiInspector.Agent.Compat;

/// <summary>
/// The Compat shim layer (design §5.3): resolves every Tier-S member once against the
/// <b>loaded</b> Avalonia version and exposes the outcome as delegates + capability flags.
/// Created once per attach.
/// </summary>
public sealed class AvaloniaCompat
{
    private AvaloniaCompat(Version avaloniaVersion)
    {
        AvaloniaVersion = avaloniaVersion;
    }

    /// <summary>Assembly version of the Avalonia.Base actually loaded in this process.</summary>
    public Version AvaloniaVersion { get; }

    /// <summary>Flag snapshot for the GetCapabilities RPC (M3).</summary>
    public CompatCapabilities Capabilities => new(
        AvaloniaVersion.ToString(),
        RawInput: false,
        StyleDiagnostics: false,
        Failures: FailureReasons());

    /// <summary>Probes the loaded Avalonia and resolves all shim members.</summary>
    public static AvaloniaCompat Create()
    {
        var version = typeof(AvaloniaObject).Assembly.GetName().Version
            ?? throw new InvalidOperationException("Loaded Avalonia.Base has no assembly version.");
        return new AvaloniaCompat(version);
    }

    private IReadOnlyList<string> FailureReasons() => [];
}
