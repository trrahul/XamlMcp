using System.Text.Json;
using AvaloniaAiInspector.Protocol.Framing;

namespace AvaloniaAiInspector.Protocol.JsonRpc;

/// <summary>
/// One JSON-RPC 2.0 session over a duplex stream, with the pre-authentication gates from
/// design §4/§9: a small frame cap and an "authenticate"-only method allowlist until the host
/// flips <see cref="IsAuthenticated"/>. Requests are handled strictly one at a time.
/// </summary>
public sealed class JsonRpcConnection
{
    /// <summary>Frame cap before authentication (design §4).</summary>
    public const int PreAuthMaxFrameBytes = 8192;

    /// <summary>Frame cap after authentication (design §4).</summary>
    public const int MaxFrameBytes = 1024 * 1024;

    /// <summary>The only method dispatched before authentication.</summary>
    public const string AuthenticateMethod = "authenticate";

    private readonly Stream _stream;
    private readonly Func<JsonRpcRequest, CancellationToken, Task<object?>> _handler;
    private readonly FrameReader _reader;
    private readonly FrameWriter _writer;

    /// <summary>Creates a connection over <paramref name="stream"/> dispatching to <paramref name="handler"/>.</summary>
    public JsonRpcConnection(Stream stream, Func<JsonRpcRequest, CancellationToken, Task<object?>> handler)
    {
        _stream = stream ?? throw new ArgumentNullException(nameof(stream));
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
        _reader = new FrameReader(stream, () => IsAuthenticated ? MaxFrameBytes : PreAuthMaxFrameBytes);
        _writer = new FrameWriter(stream);
    }

    /// <summary>
    /// Set by the host once the token handshake succeeds; widens the frame cap and
    /// lifts the method allowlist.
    /// </summary>
    public bool IsAuthenticated { get; set; }

    /// <summary>
    /// Serves the connection until the peer disconnects, a fatal protocol error occurs, or the
    /// token cancels. Never throws for peer misbehavior — it closes instead.
    /// </summary>
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                byte[]? frame;
                try
                {
                    frame = await _reader.ReadFrameAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (FramingException)
                {
                    return;
                }

                if (frame is null)
                {
                    return;
                }

                if (!await DispatchFrameAsync(frame, cancellationToken).ConfigureAwait(false))
                {
                    return;
                }
            }
        }
        finally
        {
            _stream.Dispose();
        }
    }

    private async Task<bool> DispatchFrameAsync(byte[] frame, CancellationToken cancellationToken)
    {
        JsonRpcRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<JsonRpcRequest>(frame, InspectorJson.Options);
        }
        catch (JsonException)
        {
            await WriteErrorAsync(null, -32700, "Parse error.", null, cancellationToken).ConfigureAwait(false);
            return false;
        }

        if (request is null || string.IsNullOrEmpty(request.Method))
        {
            await WriteErrorAsync(request?.Id, -32600, "Invalid request.", null, cancellationToken).ConfigureAwait(false);
            return false;
        }

        if (!IsAuthenticated && request.Method != AuthenticateMethod)
        {
            await WriteTypedErrorAsync(
                request.Id,
                InspectorErrorCode.Unauthenticated,
                "Connection is not authenticated; call authenticate first.",
                cancellationToken).ConfigureAwait(false);
            return false;
        }

        try
        {
            var result = await _handler(request, cancellationToken).ConfigureAwait(false);
            await WriteAsync(new JsonRpcResponse { Id = request.Id, Result = result }, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (InspectorRpcException ex)
        {
            await WriteTypedErrorAsync(request.Id, ex.Code, ex.Message, cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    private Task WriteTypedErrorAsync(
        JsonElement? id, InspectorErrorCode code, string message, CancellationToken cancellationToken)
    {
        var data = JsonSerializer.SerializeToElement(
            new { code = InspectorErrorCodeNames.Name(code) }, InspectorJson.Options);
        return WriteErrorAsync(id, (int)code, message, data, cancellationToken);
    }

    private Task WriteErrorAsync(
        JsonElement? id, int code, string message, JsonElement? data, CancellationToken cancellationToken)
    {
        var response = new JsonRpcResponse { Id = id, Error = new JsonRpcError(code, message, data) };
        return WriteAsync(response, cancellationToken);
    }

    private Task WriteAsync(JsonRpcResponse response, CancellationToken cancellationToken)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(response, InspectorJson.Options);
        return _writer.WriteFrameAsync(bytes, cancellationToken);
    }
}
