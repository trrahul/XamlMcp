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

/// <summary>Optional endpoint lifecycle for state that must reset on every authenticated client.</summary>
public interface IAttachmentScopedEndpoint
{
    /// <summary>Starts one authenticated attachment and returns its cleanup handle.</summary>
    IDisposable BeginAttachment();
}
