using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using XamlMcp.Protocol;
using XamlMcp.Server.Catalog;

namespace XamlMcp.Server.Tools;

/// <summary>Discovery/attach surface: find running apps and pick one; every other tool requires attach first.</summary>
[McpServerToolType]
public sealed class AppTools
{
    private readonly AgentSession _session;

    /// <summary>Creates the tool, bound to the server's single <see cref="AgentSession"/>.</summary>
    public AppTools(AgentSession session)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    /// <summary>Lists the currently running apps; the discovery pipe name and token never leave this process.</summary>
    /// <returns>InspectorJson-serialized list of running apps.</returns>
    public string ListApps()
        => ListAppsAsync(CancellationToken.None).GetAwaiter().GetResult();

    /// <summary>Asynchronously lists sanitized instances from all configured catalog sources.</summary>
    [McpServerTool(Name = "list-apps")]
    [Description(
        "Lists running apps with an attached XamlMcp agent. Run this first; attach prefers the " +
        "opaque instanceId. Desktop callers may continue to use pid.")]
    public async Task<string> ListAppsAsync(CancellationToken cancellationToken)
    {
        var apps = (await _session.ListAppsAsync(cancellationToken).ConfigureAwait(false))
            .Select(item => new SanitizedAppInfo(
                item.InstanceId,
                item.Platform,
                item.LocalProcessId,
                item.ProcessName,
                item.MainWindowTitle,
                item.FrameworkId,
                item.FrameworkVersion,
                item.StartedUtc,
                item.Device,
                item.Package))
            .ToList();

        return JsonSerializer.Serialize(new AppListResult(apps), InspectorJson.Options);
    }

    /// <summary>Attaches to the app with pid (from list-apps), replacing any previously attached app.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="CapabilitiesDto"/>.</returns>
    /// <exception cref="McpException">Unknown pid, or the agent speaks an incompatible protocol version.</exception>
    public Task<string> Attach(int pid, CancellationToken cancellationToken)
        => Attach(instanceId: null, pid, cancellationToken);

    /// <summary>Attaches by exactly one opaque instance id or legacy desktop PID.</summary>
    [McpServerTool(Name = "attach")]
    [Description(
        "Attaches to one app from list-apps, replacing any previous attachment. Prefer " +
        "instanceId; pid remains a desktop compatibility selector. Supply exactly one. Returns " +
        "per-tool capability flags.")]
    public async Task<string> Attach(
        [Description("Opaque app instance id from list-apps.")] string? instanceId = null,
        [Description("Desktop pid from list-apps; use only when instanceId is omitted.")] int? pid = null,
        CancellationToken cancellationToken = default)
    {
        var capabilities = await _session.AttachAsync(
            new AttachSelector(instanceId, pid),
            cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Serialize(capabilities, InspectorJson.Options);
    }

    /// <summary>The sanitized fields of a running app - never <c>PipeName</c> or <c>Token</c>.</summary>
    private sealed record SanitizedAppInfo(
        string InstanceId,
        string Platform,
        int? Pid,
        string ProcessName,
        string? MainWindowTitle,
        string FrameworkId,
        string FrameworkVersion,
        DateTime StartedUtc,
        string? Device,
        string? Package);

    private sealed record AppListResult(IReadOnlyList<SanitizedAppInfo> Apps);
}
