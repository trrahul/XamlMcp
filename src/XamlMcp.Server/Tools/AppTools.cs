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

    /// <summary>Binds the tool to the given session.</summary>
    public AppTools(AgentSession session)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    /// <summary>Lists sanitized info for every currently running app.</summary>
    [McpServerTool(Name = "list-apps")]
    [Description("Lists running apps with an attached XamlMcp agent. Call first; pass a result's instanceId (or desktop pid) to attach.")]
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
        => Attach(instanceId: null, pid, cancellationToken: cancellationToken);

    /// <summary>Attaches by exactly one opaque instance id or legacy desktop PID.</summary>
    [McpServerTool(Name = "attach")]
    [Description(
        "Attaches to one app from list-apps, replacing any previous attachment, and returns " +
        "per-tool capability flags. Supply exactly one selector for direct attach, or set " +
        "waitForReplacement with no selector after a prior attachment.")]
    public async Task<string> Attach(
        [Description("Opaque app instance id from list-apps.")] string? instanceId = null,
        [Description("Desktop pid from list-apps; use only when instanceId is omitted.")] int? pid = null,
        [Description("Wait for a rebuilt replacement of the most recently attached app.")] bool waitForReplacement = false,
        [Description("Replacement wait in milliseconds (1000-45000; default 20000).")] int? timeoutMs = null,
        CancellationToken cancellationToken = default)
    {
        var capabilities = await _session.AttachAsync(
            new AttachRequest(instanceId, pid, waitForReplacement, timeoutMs),
            cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Serialize(capabilities, InspectorJson.Options);
    }

    /// <summary>Releases the current app connection and its transport resources.</summary>
    [McpServerTool(Name = "detach")]
    [Description(
        "Detaches from the current app and releases its connection resources. " +
        "Call attach again before using inspection or interaction tools.")]
    public async Task<string> Detach()
    {
        await _session.DetachAsync().ConfigureAwait(false);
        return JsonSerializer.Serialize(new DetachResult(true), InspectorJson.Options);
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

    private sealed record DetachResult(bool Detached);
}
