using XamlMcp.Server.Transport;

namespace XamlMcp.Server.Catalog;

/// <summary>One internal attachable agent; credentials and connector details never cross MCP.</summary>
internal sealed record AgentCatalogItem(
    string InstanceId,
    string Platform,
    string ProcessName,
    string? MainWindowTitle,
    string FrameworkId,
    string FrameworkVersion,
    DateTime StartedUtc,
    int? LocalProcessId,
    DateTime? LocalProcessStartedUtc,
    string? Device,
    string? Package,
    string Token,
    IAgentConnector Connector)
{
    /// <summary>Returns only fields safe for diagnostics; credentials and connector details are omitted.</summary>
    public override string ToString()
        => $"AgentCatalogItem {{ InstanceId = {InstanceId}, Platform = {Platform}, "
            + $"ProcessName = {ProcessName}, FrameworkId = {FrameworkId} }}";
}

/// <summary>Exactly one caller-supplied way to select a catalog item.</summary>
internal sealed record AttachSelector(string? InstanceId, int? Pid);

/// <summary>The complete direct-or-replacement attach request from the MCP surface.</summary>
internal sealed record AttachRequest(
    string? InstanceId,
    int? Pid,
    bool WaitForReplacement,
    int? TimeoutMs);
