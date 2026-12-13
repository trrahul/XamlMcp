using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Agent.Hosting;

internal sealed class AuthenticatedAgentConnection
{
    private readonly IAgentEndpoint _endpoint;
    private readonly string _token;
    private readonly JsonRpcConnection _connection;
    private IDisposable? _attachmentScope;

    public AuthenticatedAgentConnection(
        Stream stream,
        IAgentEndpoint endpoint,
        StreamAgentServerOptions options,
        bool leaveOpen)
    {
        _endpoint = endpoint;
        _token = options.Token;
        _connection = new JsonRpcConnection(
            stream,
            options.Handler ?? endpoint.HandleAsync,
            AuthenticateAsync,
            leaveOpen: leaveOpen);
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _connection.RunAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _attachmentScope?.Dispose();
        }
    }

    private Task<object?> AuthenticateAsync(
        JsonRpcRequest request,
        CancellationToken cancellationToken)
    {
        var authentication = request.Params?.Deserialize<AuthenticateRequest>(InspectorJson.Options);
        if (authentication is null || !TokensMatch(authentication.Token))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.Unauthenticated,
                "Invalid token.");
        }

        if (_attachmentScope is null && _endpoint is IAttachmentScopedEndpoint scopedEndpoint)
        {
            _attachmentScope = scopedEndpoint.BeginAttachment();
        }

        return Task.FromResult<object?>(
            new AuthenticateResult(_endpoint.BuildCapabilities()));
    }

    private bool TokensMatch(string? presented)
        => presented is not null
           && CryptographicOperations.FixedTimeEquals(
               Encoding.UTF8.GetBytes(presented),
               Encoding.UTF8.GetBytes(_token));
}
