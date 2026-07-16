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

/// <summary>
/// Schema of the per-process discovery file
/// (<c>%LOCALAPPDATA%/AvaloniaAiInspector/instances/&lt;pid&gt;.json</c>, design §4). The MCP
/// server prunes entries whose pid is dead or whose live process start time does not match
/// <paramref name="ProcessStartedUtc"/> — the pid-reuse guard.
/// </summary>
public sealed record DiscoveryInstanceDto(
    int Pid,
    DateTime ProcessStartedUtc,
    string PipeName,
    string Token,
    string ProcessName,
    string? MainWindowTitle,
    DateTime StartedUtc,
    string AvaloniaVersion);
