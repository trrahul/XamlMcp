using System.Text.Json;
using AvaloniaAiInspector.Protocol.Framing;

namespace AvaloniaAiInspector.Protocol.JsonRpc;

/// <summary>
/// One JSON-RPC 2.0 session over a duplex stream, with the pre-authentication gates from
/// design §4/§9: a small frame cap, a read deadline, and an "authenticate"-only method
/// allowlist until the host flips <see cref="IsAuthenticated"/>. Requests are handled strictly
/// one at a time.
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
    private readonly bool _leaveOpen;
    private readonly FrameReader _reader;
    private readonly FrameWriter _writer;
    private volatile bool _isAuthenticated;

    /// <summary>Creates a connection over <paramref name="stream"/> dispatching to <paramref name="handler"/>.</summary>
    /// <param name="stream">Duplex transport stream.</param>
    /// <param name="handler">Invoked per request; throw <see cref="InspectorRpcException"/> for typed errors.</param>
    /// <param name="leaveOpen">
    /// When true the stream is not disposed when the session ends — for hosts that own and
    /// reuse the transport (e.g. a pipe server that disconnects and waits for the next client).
    /// </param>
    public JsonRpcConnection(
        Stream stream,
        Func<JsonRpcRequest, CancellationToken, Task<object?>> handler,
        bool leaveOpen = false)
    {
        _stream = stream ?? throw new ArgumentNullException(nameof(stream));
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
        _leaveOpen = leaveOpen;
        _reader = new FrameReader(stream, () => IsAuthenticated ? MaxFrameBytes : PreAuthMaxFrameBytes);
        _writer = new FrameWriter(stream);
    }

    /// <summary>
    /// Set by the host once the token handshake succeeds; widens the frame cap, lifts the method
    /// allowlist, and stops the pre-auth read deadline. Safe to set from any thread.
    /// </summary>
    public bool IsAuthenticated
    {
        get => _isAuthenticated;
        set => _isAuthenticated = value;
    }

    /// <summary>
    /// How long an unauthenticated connection may sit between frames before it is closed
    /// (the "short read deadline" of design §4). <see cref="Timeout.InfiniteTimeSpan"/> disables it.
    /// </summary>
    public TimeSpan PreAuthReadTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Serves the connection until the peer disconnects, a fatal protocol error occurs, the
    /// pre-auth deadline expires, or the token cancels. Never throws for peer or handler
    /// misbehavior — it answers with an error frame where possible and closes otherwise.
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
                    frame = await ReadWithPreAuthDeadlineAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (FramingException)
                {
                    return;
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (IOException)
                {
                    return;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }

                if (frame is null)
                {
                    return;
                }

                bool keepGoing;
                try
                {
                    keepGoing = await DispatchFrameAsync(frame, cancellationToken).ConfigureAwait(false);
                }
                catch (IOException)
                {
                    return;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }

                if (!keepGoing)
                {
                    return;
                }
            }
        }
        finally
        {
            if (!_leaveOpen)
            {
                _stream.Dispose();
            }
        }
    }

    private async Task<byte[]?> ReadWithPreAuthDeadlineAsync(CancellationToken cancellationToken)
    {
        if (IsAuthenticated || PreAuthReadTimeout == Timeout.InfiniteTimeSpan)
        {
            return await _reader.ReadFrameAsync(cancellationToken).ConfigureAwait(false);
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(PreAuthReadTimeout);
        return await _reader.ReadFrameAsync(deadline.Token).ConfigureAwait(false);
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

        if (request is null || string.IsNullOrEmpty(request.Method) || request.JsonRpc != "2.0")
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

        var wasPreAuth = !IsAuthenticated;
        var isNotification = request.Id is null;

        try
        {
            var result = await _handler(request, cancellationToken).ConfigureAwait(false);
            if (!isNotification)
            {
                await WriteAsync(
                    new JsonRpcSuccessEnvelope { Id = request.Id, Result = result },
                    cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (InspectorRpcException ex)
        {
            if (!isNotification)
            {
                await WriteTypedErrorAsync(request.Id, ex.Code, ex.Message, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            // The "never throws for handler misbehavior" contract: answer, keep serving.
            // Notifications get no answer per JSON-RPC 2.0. Exception details cross the wire
            // only on authenticated sessions (they are the developer's own diagnostics);
            // pre-auth failures stay generic (design §9).
            if (!isNotification)
            {
                var message = wasPreAuth
                    ? "Internal error."
                    : $"Internal error: {ex.GetType().Name}: {ex.Message}";
                await WriteErrorAsync(request.Id, -32603, message, null, cancellationToken).ConfigureAwait(false);
            }
        }

        // A pre-auth frame can only be an authenticate attempt; if it did not authenticate the
        // session, close instead of allowing unlimited retries (design §9).
        if (wasPreAuth && !IsAuthenticated)
        {
            return false;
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
        var envelope = new JsonRpcErrorEnvelope { Id = id, Error = new JsonRpcError(code, message, data) };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(envelope, InspectorJson.Options);
        return _writer.WriteFrameAsync(bytes, cancellationToken);
    }

    private Task WriteAsync(JsonRpcSuccessEnvelope envelope, CancellationToken cancellationToken)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(envelope, InspectorJson.Options);
        return _writer.WriteFrameAsync(bytes, cancellationToken);
    }
}
