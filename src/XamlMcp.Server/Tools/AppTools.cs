using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using XamlMcp.Protocol;

namespace XamlMcp.Server.Tools;

/// <summary>
/// Discovery/attach surface (design §5.4, amendment A1): find running apps and pick one to talk
/// to. Every other tool in <see cref="InspectionTools"/> requires <see cref="AgentSession"/> to
/// be attached first via <see cref="Attach"/>.
/// </summary>
[McpServerToolType]
public sealed class AppTools
{
    private readonly AgentSession _session;

    /// <summary>Creates the tool, bound to the server's single <see cref="AgentSession"/>.</summary>
    public AppTools(AgentSession session)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    /// <summary>
    /// Lists the currently running apps with an attached XamlMcp agent. Only an explicit
    /// allowlist of fields is serialized - the discovery file's pipe name and auth token never
    /// leave this process.
    /// </summary>
    /// <returns>
    /// <c>InspectorJson</c>-serialized <c>{ apps: [{pid, processName, mainWindowTitle,
    /// frameworkId, frameworkVersion, startedUtc}] }</c>.
    /// </returns>
    [McpServerTool(Name = "list-apps")]
    [Description(
        "Lists running apps with an attached XamlMcp agent. Run this first; attach requires a " +
        "pid from here.")]
    public string ListApps()
        => throw new NotImplementedException(); // M8 Task 3 commit B implements this.

    /// <summary>
    /// Attaches to the app with <paramref name="pid"/> (from <see cref="ListApps"/>), replacing
    /// any previously attached app, and returns the agent's capability flags - the model should
    /// check these before calling a tool that may be gated off (e.g. <c>styles</c>).
    /// </summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="CapabilitiesDto"/>.</returns>
    /// <exception cref="McpException">
    /// <paramref name="pid"/> is not among the currently running apps, or the agent speaks an
    /// incompatible protocol version.
    /// </exception>
    [McpServerTool(Name = "attach")]
    [Description(
        "Attaches to the app with the given pid (from list-apps), replacing any previously " +
        "attached app. Returns per-tool capability flags - some tools (e.g. styles) may be " +
        "unavailable depending on the app's framework/version.")]
    public Task<string> Attach(
        [Description("The pid of the app to attach to, as reported by list-apps.")] int pid,
        CancellationToken cancellationToken)
        => throw new NotImplementedException(); // M8 Task 3 commit B implements this.
}
