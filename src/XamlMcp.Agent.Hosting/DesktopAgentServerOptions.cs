using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Agent.Hosting;

/// <summary>Desktop host options; defaults serve production and overrides serve tests.</summary>
public sealed record DesktopAgentServerOptions
{
    /// <summary>Discovery directory override; null uses the standard XamlMcp discovery path.</summary>
    public string? DiscoveryDirectory { get; init; }

    /// <summary>Post-auth request handler override; null dispatches to the endpoint.</summary>
    public Func<JsonRpcRequest, CancellationToken, Task<object?>>? Handler { get; init; }
}
