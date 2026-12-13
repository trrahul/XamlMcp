using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text.Json;
using XamlMcp.Protocol;
using XamlMcp.Protocol.Framing;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Tests.Mcp;

/// <summary>
/// A real named-pipe JSON-RPC server for <see cref="AgentClient"/> tests: reuses the Protocol's
/// <see cref="JsonRpcConnection"/> (the same class the real agent host runs) with a scripted
/// per-method handler table, and mimics <c>InspectorServer</c>'s authenticate contract exactly -
/// same error code/message, same one-connection-at-a-time pipe, same close-on-failed-auth
/// behavior - so client-side tests exercise the real wire contract rather than a hand-rolled one.
/// </summary>
public sealed class FakeAgent : IAsyncDisposable
{
    private readonly CapabilitiesDto _capabilities;
    private readonly Dictionary<string, Func<JsonElement?, object?>> _handlers = new();
    private readonly Dictionary<string, Func<JsonElement?, CancellationToken, object?>> _cancelableHandlers = new();
    private readonly Dictionary<string, JsonElement?> _lastParams = new();
    private readonly object _lastParamsLock = new();
    private readonly CancellationTokenSource _stopping = new();
    private Task? _acceptLoop;
    private int _disposed;
    private string? _rawMethod;
    private Func<JsonRpcRequest, byte[]>? _rawResponder;
    private volatile Stream? _currentStream;

    /// <summary>Creates the agent with a random pipe name/token and the given capabilities payload.</summary>
    public FakeAgent(CapabilitiesDto capabilities)
    {
        _capabilities = capabilities ?? throw new ArgumentNullException(nameof(capabilities));

        var pipeName = $"xamlmcp-test.{Guid.NewGuid()}";
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

        using var process = Process.GetCurrentProcess();
        Instance = new DiscoveryInstanceDto(
            SchemaVersion: ProtocolInfo.DiscoverySchemaVersion,
            Pid: Environment.ProcessId,
            ProcessStartedUtc: process.StartTime.ToUniversalTime(),
            PipeName: pipeName,
            Token: token,
            ProcessName: process.ProcessName,
            MainWindowTitle: null,
            StartedUtc: DateTime.UtcNow,
            FrameworkId: "avalonia",
            FrameworkVersion: "11.3.18");
    }

    /// <summary>The discovery record a client would read from disk in production.</summary>
    public DiscoveryInstanceDto Instance { get; }

    /// <summary>Registers (or replaces) the scripted response for <paramref name="method"/>.</summary>
    public void Handle(string method, Func<JsonElement?, object?> responder)
        => _handlers[method] = responder;

    /// <summary>
    /// Registers (or replaces) a scripted response for <paramref name="method"/> that also
    /// receives the connection's cancellation token - for a handler that deliberately blocks (a
    /// timeout test), so it can wait on the token instead of Thread.Sleep(Timeout.Infinite),
    /// letting server-side teardown reclaim the thread once the accept loop is cancelled.
    /// </summary>
    public void HandleCancelable(string method, Func<JsonElement?, CancellationToken, object?> responder)
        => _cancelableHandlers[method] = responder;

    /// <summary>
    /// Registers a raw-frame responder for <paramref name="method"/>: instead of returning a
    /// value that <see cref="JsonRpcConnection"/> wraps in a normal success envelope, the
    /// connection writes exactly the bytes <paramref name="rawResponder"/> produces (given the
    /// raw incoming request, so it can echo the id the client expects) and then ends the
    /// session, bypassing the framework's own envelope construction entirely. Only for tests
    /// that need to put a wire-invalid shape (e.g. a non-string <c>error.message</c>) in front
    /// of the client - every other scripted behavior should use <see cref="Handle"/>.
    /// </summary>
    public void HandleRaw(string method, Func<JsonRpcRequest, byte[]> rawResponder)
    {
        _rawMethod = method;
        _rawResponder = rawResponder;
    }

    /// <summary>The raw params of the most recent request for <paramref name="method"/>, cloned.</summary>
    public JsonElement? LastParams(string method)
    {
        lock (_lastParamsLock)
        {
            return _lastParams.TryGetValue(method, out var value) ? value : null;
        }
    }

    /// <summary>Starts the accept loop; one connection is served at a time, like the real host.</summary>
    public void Start()
        => _acceptLoop = Task.Run(() => AcceptLoopAsync(_stopping.Token));

    private async Task AcceptLoopAsync(CancellationToken stopping)
    {
        // Match DesktopAgentServer: preserve Unix backlog connections, but close Windows
        // sessions normally so a delayed client can still read its final error response.
        var reuseListener = !OperatingSystem.IsWindows();
        var firstListener = true;
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                var options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
                if (!reuseListener && firstListener)
                {
                    options |= PipeOptions.FirstPipeInstance;
                }

                using var pipe = new NamedPipeServerStream(
                    Instance.PipeName,
                    PipeDirection.InOut,
                    maxNumberOfServerInstances: reuseListener ? 1 : NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    options,
                    inBufferSize: 0,
                    outBufferSize: reuseListener ? 0 : 16 * 1024);
                firstListener = false;

                do
                {
                    await pipe.WaitForConnectionAsync(stopping).ConfigureAwait(false);
                    _currentStream = pipe;
                    try
                    {
                        var connection = new JsonRpcConnection(
                            pipe, HandleAsync, authenticator: AuthenticateAsync, leaveOpen: reuseListener);
                        await connection.RunAsync(stopping).ConfigureAwait(false);
                    }
                    finally
                    {
                        _currentStream = null;
                        if (reuseListener)
                        {
                            pipe.Disconnect();
                        }
                    }
                }
                while (reuseListener && !stopping.IsCancellationRequested);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                // Recreate a failed listener rather than retrying the poisoned instance.
                try
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(100), stopping).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    private async Task<object?> AuthenticateAsync(JsonRpcRequest request, CancellationToken cancellationToken)
    {
        await WriteRawIfScriptedAsync(request, cancellationToken).ConfigureAwait(false);

        var authentication = request.Params?.Deserialize<AuthenticateRequest>(InspectorJson.Options);
        if (authentication is null || authentication.Token != Instance.Token)
        {
            // Exact code+message of InspectorServer.HandleWithAuthAsync (Hosting/InspectorServer.cs:187).
            throw new InspectorRpcException(InspectorErrorCode.Unauthenticated, "Invalid token.");
        }

        return new AuthenticateResult(_capabilities);
    }

    private async Task<object?> HandleAsync(JsonRpcRequest request, CancellationToken cancellationToken)
    {
        await WriteRawIfScriptedAsync(request, cancellationToken).ConfigureAwait(false);

        lock (_lastParamsLock)
        {
            _lastParams[request.Method] = request.Params?.Clone();
        }

        if (_cancelableHandlers.TryGetValue(request.Method, out var cancelableHandler))
        {
            return cancelableHandler(request.Params, cancellationToken);
        }

        if (_handlers.TryGetValue(request.Method, out var handler))
        {
            return handler(request.Params);
        }

        throw new InspectorRpcException(InspectorErrorCode.MethodNotFound, $"Unknown method '{request.Method}'.");
    }

    // A scripted raw responder can stand in for any method - including "authenticate" itself -
    // producing wire-invalid shapes (garbage JSON, null capabilities) the normal paths never emit.
    private async Task WriteRawIfScriptedAsync(JsonRpcRequest request, CancellationToken cancellationToken)
    {
        if (request.Method != _rawMethod || _rawResponder is null)
        {
            return;
        }

        var stream = _currentStream
            ?? throw new InvalidOperationException("No active connection to write the raw frame to.");
        var bytes = _rawResponder(request);
        await new FrameWriter(stream).WriteFrameAsync(bytes, cancellationToken).ConfigureAwait(false);

        // JsonRpcConnection.DispatchFrameAsync writes nothing for OperationCanceledException
        // (it just ends the session) - that is exactly what we need, since we already wrote
        // the response ourselves and a second, normal envelope would corrupt the stream.
        throw new OperationCanceledException("Raw response already written by the test double.");
    }

    /// <summary>Stops the accept loop. Bounded wait: a scripted handler that intentionally never
    /// returns (the timeout tests) must not hang teardown - the loop task is abandoned rather
    /// than awaited unconditionally.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _stopping.Cancel();
        var loop = _acceptLoop;
        if (loop is not null)
        {
            try
            {
                await Task.WhenAny(loop, Task.Delay(TimeSpan.FromMilliseconds(500))).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Best-effort teardown; a stuck scripted handler must not fail the test's Dispose.
            }
        }

        _stopping.Dispose();
    }
}
