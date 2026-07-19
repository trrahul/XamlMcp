using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Agent.Hosting;

internal sealed class AuthenticatedAgentConnection
{
    private readonly IAgentEndpoint _endpoint;
    private readonly Func<JsonRpcRequest, CancellationToken, Task<object?>> _handler;
    private readonly string _token;
    private readonly JsonRpcConnection _connection;

    public AuthenticatedAgentConnection(
        Stream stream,
        IAgentEndpoint endpoint,
        StreamAgentServerOptions options)
    {
        _endpoint = endpoint;
        _handler = options.Handler ?? endpoint.HandleAsync;
        _token = options.Token;
        _connection = new JsonRpcConnection(stream, HandleAsync);
    }

    public Task RunAsync(CancellationToken cancellationToken)
        => _connection.RunAsync(cancellationToken);

    private Task<object?> HandleAsync(
        JsonRpcRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Method == JsonRpcConnection.AuthenticateMethod)
        {
            var authentication = request.Params?.Deserialize<AuthenticateRequest>(InspectorJson.Options);
            if (authentication is null || !TokensMatch(authentication.Token))
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.Unauthenticated,
                    "Invalid token.");
            }

            _connection.IsAuthenticated = true;
            return Task.FromResult<object?>(
                new AuthenticateResult(_endpoint.BuildCapabilities()));
        }

        return _handler(request, cancellationToken);
    }

    private bool TokensMatch(string? presented)
        => presented is not null
           && CryptographicOperations.FixedTimeEquals(
               Encoding.UTF8.GetBytes(presented),
               Encoding.UTF8.GetBytes(_token));
}
