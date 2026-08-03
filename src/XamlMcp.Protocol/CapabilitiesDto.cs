namespace XamlMcp.Protocol;

/// <summary>Agent self-description with per-tool capability flags.</summary>
public sealed record CapabilitiesDto(
    string Product,
    string ProductVersion,
    int ProtocolVersion,
    string FrameworkId,
    string FrameworkVersion,
    IReadOnlyDictionary<string, bool> Tools,
    AttachmentInfoDto? Attachment = null);

/// <summary>Server-added metadata describing how the current app attachment was established.</summary>
public sealed record AttachmentInfoDto(string InstanceId, bool Replacement);

/// <summary>First call on every connection: the per-launch token from the discovery file.</summary>
public sealed record AuthenticateRequest(string Token);

/// <summary>Successful authentication response.</summary>
public sealed record AuthenticateResult(CapabilitiesDto Capabilities);

/// <summary>Schema of the per-process discovery file; the server prunes dead pids or mismatched start times.</summary>
public sealed record DiscoveryInstanceDto(
    int SchemaVersion,
    int Pid,
    DateTime ProcessStartedUtc,
    string PipeName,
    string Token,
    string ProcessName,
    string? MainWindowTitle,
    DateTime StartedUtc,
    string FrameworkId,
    string FrameworkVersion);
