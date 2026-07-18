using System.IO.Pipes;
using System.Text.Json;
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
/// <remarks>
/// M8 Task 1 skeleton: the wire logic (<see cref="ConnectAsync"/>, <see cref="CallAsync"/>)
/// is not implemented yet - it lands in the follow-up commit once the red tests confirm this
/// skeleton compiles and the tests fail for the right reason.
/// </remarks>
public sealed class AgentClient : IAsyncDisposable
{
    /// <summary>
    /// Cap on a response frame's body. NOT <see cref="JsonRpcConnection.MaxFrameBytes"/> - that
    /// is the agent's 1 MiB REQUEST cap. Derived from open-asset's 8 MiB raw server ceiling:
    /// base64 inflates that by 4/3 (~10.7 MiB) plus JSON envelope overhead, rounded up.
    /// </summary>
    public const int MaxResponseFrameBytes = 16 * 1024 * 1024;

    private readonly NamedPipeClientStream _pipe;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile bool _isDead;

    private AgentClient(NamedPipeClientStream pipe)
    {
        _pipe = pipe;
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
    /// internal 5 s deadline covers both the pipe connect and the authenticate round-trip.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Connect timed out or the agent rejected the token.
    /// M8 Task 3 will translate this to McpException at the tool layer.
    /// </exception>
    public static Task<AgentClient> ConnectAsync(
        DiscoveryInstanceDto instance, CancellationToken cancellationToken = default)
        => throw new NotImplementedException();

    /// <summary>
    /// Sends one JSON-RPC request and returns a clone of its result element. Single-flight:
    /// concurrent callers serialize behind a semaphore rather than interleaving on the wire.
    /// </summary>
    /// <exception cref="InspectorRpcException">The agent answered with a typed error.</exception>
    /// <exception cref="AgentDisconnectedException">The transport failed or the peer closed.</exception>
    /// <exception cref="AgentTimeoutException">The call exceeded <see cref="CallTimeout"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task<JsonElement> CallAsync(
        string method, object? parameters, CancellationToken cancellationToken = default)
        => throw new NotImplementedException();

    /// <summary>Marks the client dead and disposes the underlying pipe.</summary>
    public async ValueTask DisposeAsync()
    {
        _isDead = true;
        _gate.Dispose();
        await _pipe.DisposeAsync().ConfigureAwait(false);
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
