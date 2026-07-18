using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using XamlMcp.Protocol;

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
    [McpServerTool(Name = "list-apps")]
    [Description(
        "Lists running apps with an attached XamlMcp agent. Run this first; attach requires a " +
        "pid from here.")]
    public string ListApps()
    {
        var apps = AppCatalog.ListLive(_session.DirectoryOverride)
            .Select(instance => new SanitizedAppInfo(
                instance.Pid,
                instance.ProcessName,
                instance.MainWindowTitle,
                instance.FrameworkId,
                instance.FrameworkVersion,
                instance.StartedUtc))
            .ToList();

        return JsonSerializer.Serialize(new AppListResult(apps), InspectorJson.Options);
    }

    /// <summary>Attaches to the app with pid (from list-apps), replacing any previously attached app.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="CapabilitiesDto"/>.</returns>
    /// <exception cref="McpException">Unknown pid, or the agent speaks an incompatible protocol version.</exception>
    [McpServerTool(Name = "attach")]
    [Description(
        "Attaches to the app with the given pid (from list-apps), replacing any previously " +
        "attached app. Returns per-tool capability flags - some tools (e.g. styles) may be " +
        "unavailable depending on the app's framework/version.")]
    public async Task<string> Attach(
        [Description("The pid of the app to attach to, as reported by list-apps.")] int pid,
        CancellationToken cancellationToken)
    {
        var capabilities = await _session.AttachAsync(pid, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Serialize(capabilities, InspectorJson.Options);
    }

    /// <summary>The sanitized fields of a running app - never <c>PipeName</c> or <c>Token</c>.</summary>
    private sealed record SanitizedAppInfo(
        int Pid,
        string ProcessName,
        string? MainWindowTitle,
        string FrameworkId,
        string FrameworkVersion,
        DateTime StartedUtc);

    private sealed record AppListResult(IReadOnlyList<SanitizedAppInfo> Apps);
}
