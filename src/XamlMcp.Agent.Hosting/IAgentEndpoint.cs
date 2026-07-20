using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Agent.Hosting;

/// <summary>Per-framework agent implementation surface.</summary>
public interface IAgentEndpoint
{
    /// <summary>Builds the current framework and tool capability description.</summary>
    CapabilitiesDto BuildCapabilities();

    /// <summary>Handles one authenticated JSON-RPC request.</summary>
    Task<object?> HandleAsync(JsonRpcRequest request, CancellationToken cancellationToken);
}
