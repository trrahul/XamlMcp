using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Agent.Hosting;

/// <summary>Authentication and dispatch policy for one connected agent stream.</summary>
public sealed record StreamAgentServerOptions
{
    /// <summary>Per-launch authentication token expected as the first JSON-RPC call.</summary>
    public required string Token { get; init; }

    /// <summary>Post-auth request handler override; null dispatches to the endpoint.</summary>
    public Func<JsonRpcRequest, CancellationToken, Task<object?>>? Handler { get; init; }
}
