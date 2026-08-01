using System.Text.Json;
using XamlMcp.Protocol.Framing;

namespace XamlMcp.Protocol.JsonRpc;

/// <summary>One JSON-RPC 2.0 session over a stream, one request at a time; only authenticate runs pre-auth.</summary>
public sealed class JsonRpcConnection
{
    /// <summary>Frame cap before authentication.</summary>
    public const int PreAuthMaxFrameBytes = 8192;

    /// <summary>Frame cap after authentication.</summary>
    public const int MaxFrameBytes = 1024 * 1024;

    /// <summary>The only method dispatched before authentication.</summary>
    public const string AuthenticateMethod = "authenticate";

    private readonly Stream _stream;
    private readonly Func<JsonRpcRequest, CancellationToken, Task<object?>> _handler;
    private readonly Func<JsonRpcRequest, CancellationToken, Task<object?>>? _authenticator;
    private readonly bool _leaveOpen;
    private readonly FrameReader _reader;
    private readonly FrameWriter _writer;
    private volatile bool _isAuthenticated;

    /// <summary>Creates a connection with the legacy leave-open contract and no authenticator.</summary>
    public JsonRpcConnection(
        Stream stream,
        Func<JsonRpcRequest, CancellationToken, Task<object?>> handler,
        bool leaveOpen = false)
        : this(stream, handler, authenticator: null, startAuthenticated: false, leaveOpen)
    {
    }

    /// <summary>
    /// Creates a connection over the stream; dispatches post-auth requests to <paramref name="handler"/>.
    /// When <paramref name="authenticator"/> is supplied the connection intercepts the authenticate
    /// method itself, invoking it (returns the AuthenticateResult payload or throws
    /// <see cref="InspectorRpcException"/>) and flipping the private auth state on success.
    /// <paramref name="startAuthenticated"/> begins the session already authenticated.
    /// </summary>
    public JsonRpcConnection(
        Stream stream,
        Func<JsonRpcRequest, CancellationToken, Task<object?>> handler,
        Func<JsonRpcRequest, CancellationToken, Task<object?>>? authenticator,
        bool startAuthenticated = false,
        bool leaveOpen = false)
    {
        _stream = stream ?? throw new ArgumentNullException(nameof(stream));
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
        _authenticator = authenticator;
        _isAuthenticated = startAuthenticated;
        _leaveOpen = leaveOpen;
        _reader = new FrameReader(stream, () => IsAuthenticated ? MaxFrameBytes : PreAuthMaxFrameBytes);
        _writer = new FrameWriter(stream);
    }

    /// <summary>True once the handshake succeeds; widens the frame cap and lifts the method allowlist.</summary>
    public bool IsAuthenticated => _isAuthenticated;

    /// <summary>How long an idle connection may sit pre-auth before closing; InfiniteTimeSpan disables it.</summary>
    public TimeSpan PreAuthReadTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Serves the connection until disconnect, deadline, or cancellation; never throws.</summary>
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
                catch (Exception ex) when (ex is FramingException
                    or OperationCanceledException or IOException or ObjectDisposedException)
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
                catch (Exception ex) when (ex is IOException or ObjectDisposedException)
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
                null,
                cancellationToken).ConfigureAwait(false);
            return false;
        }

        var wasPreAuth = !IsAuthenticated;
        var isNotification = request.Id is null;
        var authenticating = request.Method == AuthenticateMethod && _authenticator is not null;

        try
        {
            object? result;
            if (authenticating)
            {
                result = await _authenticator!(request, cancellationToken).ConfigureAwait(false);
                _isAuthenticated = true;
            }
            else
            {
                result = await _handler(request, cancellationToken).ConfigureAwait(false);
            }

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
                await WriteTypedErrorAsync(request.Id, ex.Code, ex.Message, ex.Details, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            // Never throws for handler misbehavior: answer and keep serving (notifications get no
            // answer). Exception details cross the wire only on authenticated sessions; pre-auth stays generic.
            if (!isNotification)
            {
                var message = wasPreAuth
                    ? "Internal error."
                    : $"Internal error: {ex.GetType().Name}: {ex.Message}";
                await WriteErrorAsync(request.Id, -32603, message, null, cancellationToken).ConfigureAwait(false);
            }
        }

        // A pre-auth frame can only be an authenticate attempt; if it did not authenticate the
        // session, close instead of allowing unlimited retries.
        if (wasPreAuth && !IsAuthenticated)
        {
            return false;
        }

        return true;
    }

    private Task WriteTypedErrorAsync(
        JsonElement? id, InspectorErrorCode code, string message, object? details, CancellationToken cancellationToken)
    {
        var data = JsonSerializer.SerializeToElement(
            new { code = InspectorErrorCodeNames.Name(code), details }, InspectorJson.Options);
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
