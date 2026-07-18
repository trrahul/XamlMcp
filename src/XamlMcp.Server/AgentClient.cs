using System.IO.Pipes;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModelContextProtocol;
using XamlMcp.Protocol;
using XamlMcp.Protocol.Framing;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Server;

/// <summary>
/// One authenticated named-pipe JSON-RPC session to one agent (design §4/§9): connects,
/// authenticates with the discovery instance's token, and serializes every subsequent
/// <see cref="CallAsync"/> over the single duplex stream. A transport failure or a timed-out
/// call marks the client dead (<see cref="IsDead"/>); every call after that fails immediately
/// without touching the stream.
/// </summary>
public sealed class AgentClient : IAsyncDisposable
{
    /// <summary>
    /// Cap on a response frame's body. NOT <see cref="JsonRpcConnection.MaxFrameBytes"/> - that
    /// is the agent's 1 MiB REQUEST cap. Derived from open-asset's 8 MiB raw server ceiling:
    /// base64 inflates that by 4/3 (~10.7 MiB) plus JSON envelope overhead, rounded up.
    /// </summary>
    public const int MaxResponseFrameBytes = 16 * 1024 * 1024;

    private static readonly TimeSpan s_connectDeadline = TimeSpan.FromSeconds(5);

    private readonly NamedPipeClientStream _pipe;
    private readonly FrameReader _reader;
    private readonly FrameWriter _writer;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private int _nextId;
    private volatile bool _isDead;

    private AgentClient(NamedPipeClientStream pipe)
    {
        _pipe = pipe;
        _reader = new FrameReader(pipe, () => MaxResponseFrameBytes);
        _writer = new FrameWriter(pipe);
    }

    /// <summary>The agent's self-description, captured from the authenticate response.</summary>
    public CapabilitiesDto Capabilities { get; private set; } = null!;

    /// <summary>
    /// True once a transport failure or timed-out call has made this session unusable; every
    /// subsequent <see cref="CallAsync"/> throws <see cref="AgentDisconnectedException"/>
    /// immediately without touching the stream.
    /// </summary>
    public bool IsDead => _isDead;

    /// <summary>
    /// How long a single <see cref="CallAsync"/> may run before it fails with
    /// <see cref="AgentTimeoutException"/>. Defaults to 30 s (the agent has its own 5 s +
    /// settle budget; this is the outer guard so a hung agent cannot hang the MCP session
    /// forever). Settable for tests.
    /// </summary>
    public TimeSpan CallTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Connects to <paramref name="instance"/>'s pipe and authenticates with its token. An
    /// internal 5 s deadline covers both the pipe connect and the authenticate round-trip -
    /// <see cref="NamedPipeClientStream.ConnectAsync(int)"/> would otherwise wait forever on a
    /// half-dead pipe. Every failed connect/auth path disposes the stream before throwing.
    /// </summary>
    /// <exception cref="McpException">
    /// Connect timed out or the agent rejected the token.
    /// </exception>
    public static async Task<AgentClient> ConnectAsync(
        DiscoveryInstanceDto instance, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instance);

        // CurrentUserOnly (design §9: "CurrentUserOnly is still always set, as best-effort
        // hardening") is not optional here even though the server side already sets it: this
        // client sends the discovery token as the very first frame on the wire (the authenticate
        // call below), before it has any other way to know it dialed the real agent. Without
        // CurrentUserOnly, a same-named pipe pre-created by a different, non-owning user (a
        // squat race between the agent's `CreateNamedPipe` and this connect) would receive that
        // token; CurrentUserOnly makes the OS verify same-user ownership as part of the connect
        // itself, before any bytes - including the token - go out.
        var pipe = new NamedPipeClientStream(
            ".", instance.PipeName, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(s_connectDeadline);

            try
            {
                await pipe.ConnectAsync(Timeout.Infinite, deadline.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // pid only - never PipeName/Token; those must never cross the MCP boundary.
                throw new McpException($"Timed out connecting to the agent (pid {instance.Pid}).");
            }

            var client = new AgentClient(pipe);
            AuthenticateResult authenticated;
            try
            {
                var result = await client.ExecuteAsync(
                    JsonRpcConnection.AuthenticateMethod,
                    new AuthenticateRequest(instance.Token),
                    deadline.Token,
                    cancellationToken).ConfigureAwait(false);

                AuthenticateResult? parsed;
                try
                {
                    parsed = result.Deserialize<AuthenticateResult>(InspectorJson.Options);
                }
                catch (JsonException)
                {
                    // Never let the raw JsonException (or its message, which may echo wire
                    // content) escape - the SDK suppresses non-McpException messages anyway, so
                    // surface a sanitized, actionable one instead.
                    throw new McpException("Agent handshake returned a malformed result.");
                }

                if (parsed is null || parsed.Capabilities is null)
                {
                    // A null result is already McpException-worthy on its own account; a
                    // non-null result with a null Capabilities is the same "malformed handshake"
                    // shape from the caller's point of view, so both share one message and one
                    // throw site instead of two subtly different ones.
                    throw new McpException("Agent handshake returned a malformed result.");
                }

                authenticated = parsed;
            }
            catch (AgentTimeoutException)
            {
                throw new McpException("Timed out authenticating with the agent.");
            }
            catch (InspectorRpcException ex)
            {
                throw new McpException($"Agent authentication failed: {ex.Message}");
            }
            catch (AgentDisconnectedException ex)
            {
                throw new McpException("Agent closed the connection during authentication.", ex);
            }

            client.Capabilities = authenticated.Capabilities;
            return client;
        }
        catch
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Sends one JSON-RPC request and returns a clone of its result element. Single-flight:
    /// concurrent callers serialize behind a semaphore rather than interleaving on the wire.
    /// Cancelling <paramref name="cancellationToken"/> while still queued behind another call
    /// is safe - no I/O has happened yet, so the client is not marked dead.
    /// </summary>
    /// <exception cref="InspectorRpcException">The agent answered with a typed error.</exception>
    /// <exception cref="AgentDisconnectedException">The transport failed or the peer closed.</exception>
    /// <exception cref="AgentTimeoutException">The call exceeded <see cref="CallTimeout"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task<JsonElement> CallAsync(
        string method, object? parameters, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(method);
        if (_isDead)
        {
            throw new AgentDisconnectedException("The agent connection is no longer usable.");
        }

        // Acquired with the caller's own token: if cancellation fires while still queued behind
        // another in-flight call, WaitAsync throws before this method ever touches the stream,
        // so the client stays alive for the next caller.
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_isDead)
            {
                throw new AgentDisconnectedException("The agent connection is no longer usable.");
            }

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(CallTimeout);
            return await ExecuteAsync(method, parameters, deadline.Token, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// The shared write-request/read-response cycle behind both <see cref="ConnectAsync"/>'s
    /// authenticate call and <see cref="CallAsync"/>. <paramref name="deadlineToken"/> is the
    /// linked token that also carries the internal timeout; <paramref name="callerToken"/> is
    /// the original caller token, consulted only to tell "the caller cancelled" apart from
    /// "the internal deadline fired" when <paramref name="deadlineToken"/> cancels.
    /// </summary>
    private async Task<JsonElement> ExecuteAsync(
        string method, object? parameters, CancellationToken deadlineToken, CancellationToken callerToken)
    {
        var id = Interlocked.Increment(ref _nextId);
        // Set immediately before the first WriteFrameAsync: once true, request bytes may already
        // be on the wire (or the response only partly read), so the stream can no longer be
        // trusted for a later call even if THIS call's own cancellation is the caller's own.
        var ioStarted = false;
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(
                new WireRequest { Id = id, Method = method, Params = parameters }, InspectorJson.Options);

            ioStarted = true;
            await _writer.WriteFrameAsync(bytes, deadlineToken).ConfigureAwait(false);

            var frame = await _reader.ReadFrameAsync(deadlineToken).ConfigureAwait(false)
                ?? throw Fatal("The agent closed the connection.", null);

            return ParseResponse(frame, id);
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
        {
            // The linked token fired but the caller did not cancel - that is the internal
            // deadline. I/O may be mid-flight and unsynchronized, so the client cannot be
            // trusted for any later call.
            _isDead = true;
            throw new AgentTimeoutException($"Agent call '{method}' timed out.");
        }
        catch (OperationCanceledException) when (ioStarted)
        {
            // The caller cancelled its own token, but only after I/O had already started -
            // the stream is left unsynchronized for the next call, so mark the client dead.
            // The exception type stays OperationCanceledException: callers must still see their
            // own cancellation, only the client's liveness state changes.
            _isDead = true;
            throw;
        }
        catch (IOException ex)
        {
            // FramingException (malformed/oversized frame) is itself an IOException, so this
            // also covers the reader's own protocol failures, not just physical transport ones.
            throw Fatal("The agent connection failed.", ex);
        }
        catch (ObjectDisposedException ex)
        {
            // DisposeAsync raced this call and tore down the pipe mid read/write. Same fatal/dead
            // path as a physical transport failure - mirrors JsonRpcConnection.RunAsync, which
            // catches this exact exception for the same reason on the server side.
            throw Fatal("The agent connection failed.", ex);
        }
        catch (JsonException ex)
        {
            throw Fatal("The agent sent malformed JSON.", ex);
        }
    }

    /// <summary>
    /// Validates the response envelope (<c>jsonrpc == "2.0"</c>, id echoes <paramref
    /// name="expectedId"/>, exactly one of <c>result</c>/<c>error</c>) and returns a clone of
    /// the result element, or throws the typed agent error. Any envelope shape violation is
    /// treated as a fatal transport failure - a peer that cannot speak the protocol correctly
    /// cannot be trusted for the next call either.
    /// </summary>
    private JsonElement ParseResponse(byte[] frame, int expectedId)
    {
        using var document = JsonDocument.Parse(frame);
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("jsonrpc", out var jsonRpc)
            || jsonRpc.ValueKind != JsonValueKind.String
            || jsonRpc.GetString() != "2.0"
            || !root.TryGetProperty("id", out var idElement)
            || idElement.ValueKind != JsonValueKind.Number
            || !idElement.TryGetInt32(out var id)
            || id != expectedId)
        {
            throw Fatal("The agent sent an invalid response envelope.", null);
        }

        var hasResult = root.TryGetProperty("result", out var resultElement);
        var hasError = root.TryGetProperty("error", out var errorElement);
        if (hasResult == hasError)
        {
            throw Fatal("The agent response had neither or both of result/error.", null);
        }

        if (hasError)
        {
            if (errorElement.ValueKind != JsonValueKind.Object
                || !errorElement.TryGetProperty("code", out var codeElement)
                || !codeElement.TryGetInt32(out var code)
                || !errorElement.TryGetProperty("message", out var messageElement)
                || messageElement.ValueKind != JsonValueKind.String)
            {
                throw Fatal("The agent sent a malformed error envelope.", null);
            }

            // error.data.code (if present) is informational only - the numeric code above is
            // the wire contract; the enum happily holds values it does not itself define.
            throw new InspectorRpcException((InspectorErrorCode)code, messageElement.GetString() ?? "");
        }

        return resultElement.Clone();
    }

    private AgentDisconnectedException Fatal(string message, Exception? innerException)
    {
        _isDead = true;
        return innerException is null
            ? new AgentDisconnectedException(message)
            : new AgentDisconnectedException(message, innerException);
    }

    /// <summary>Marks the client dead and disposes the underlying pipe.</summary>
    public async ValueTask DisposeAsync()
    {
        _isDead = true;

        // _gate is deliberately NOT disposed here. A SemaphoreSlim holds no unmanaged resources
        // unless something has read its AvailableWaitHandle (this class never does), so skipping
        // Dispose costs nothing. Disposing it would race an in-flight CallAsync: its
        // `finally { _gate.Release(); }` would throw ObjectDisposedException, masking the call's
        // real outcome (the AgentDisconnectedException this very dispose race is supposed to
        // produce via ExecuteAsync's ObjectDisposedException/IOException handling below).
        await _pipe.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Write-side request shape: unlike <see cref="JsonRpcRequest"/> (read-side, <c>Id</c> is a
    /// raw <see cref="JsonElement"/> for arbitrary echoing), this client always sends a
    /// monotonically increasing integer id it can match against the response.
    /// </summary>
    private sealed record WireRequest
    {
        [JsonPropertyName("jsonrpc")]
        public string JsonRpc { get; init; } = "2.0";

        public int Id { get; init; }

        public string Method { get; init; } = "";

        public object? Params { get; init; }
    }
}

/// <summary>
/// Thrown when the agent connection is no longer usable: the peer closed it, sent a malformed
/// or invalid response envelope, or a read/write failed. The client that threw this is marked
/// dead (<see cref="AgentClient.IsDead"/>) - every later call fails the same way immediately.
/// </summary>
public sealed class AgentDisconnectedException : Exception
{
    /// <summary>Creates the exception with an actionable message.</summary>
    public AgentDisconnectedException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with an actionable message and the underlying transport failure.</summary>
    public AgentDisconnectedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Thrown when a call does not complete within <see cref="AgentClient.CallTimeout"/>. The
/// client is marked dead afterwards - a hung agent leaves the stream mid read/write with no
/// safe way to resynchronize for the next call.
/// </summary>
public sealed class AgentTimeoutException : Exception
{
    /// <summary>Creates the exception with an actionable message.</summary>
    public AgentTimeoutException(string message)
        : base(message)
    {
    }
}
