using ModelContextProtocol;
using XamlMcp.Protocol;

namespace XamlMcp.Server;

/// <summary>
/// The one attached-app handle (design §5.4): a single, possibly-null <see cref="AgentClient"/>
/// behind a state machine, so tool calls (which the MCP SDK may dispatch concurrently with an
/// in-flight attach) never observe or mutate the client mid-transition. Every state transition -
/// attach, detach, conditional detach - runs under one async gate.
/// </summary>
public sealed class AgentSession : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// Written only under <see cref="_gate"/> (every method above/below that assigns it), but
    /// read lock-free by <see cref="Current"/> and <see cref="Require"/> - a tool call must never
    /// block on an in-flight attach/detach just to read the pointer. <c>volatile</c> guarantees
    /// those reads observe the latest published value instead of a stale, thread-cached one;
    /// correctness under a genuine race relies on the dead-client contract, not on catching the
    /// exact instant of the swap - a reader that wins the race against a concurrent detach still
    /// gets a real (if about-to-be-replaced) client, and a call against it fails as
    /// agent-disconnected/agent-timeout rather than silently misbehaving.
    /// </summary>
    private volatile AgentClient? _current;

    /// <summary>
    /// Set only inside <see cref="DisposeAsync"/>, itself only ever read/written while holding
    /// <see cref="_gate"/> - so it is safe as a plain <c>bool</c>, no <c>Interlocked</c> needed.
    /// </summary>
    private bool _disposed;

    /// <summary>
    /// Creates a detached session. <paramref name="directoryOverride"/> is forwarded to every
    /// <see cref="AppCatalog.ListLive"/> lookup <see cref="AttachAsync"/> makes - tests pass a
    /// temp directory instead of the OS default.
    /// </summary>
    public AgentSession(string? directoryOverride = null)
    {
        DirectoryOverride = directoryOverride;
    }

    /// <summary>The discovery directory override passed to the constructor, if any.</summary>
    public string? DirectoryOverride { get; }

    /// <summary>The currently attached client, or null if the session is detached.</summary>
    public AgentClient? Current => _current;

    /// <summary>
    /// Attaches to <paramref name="pid"/>: looks it up among <see cref="AppCatalog.ListLive"/>,
    /// disposes the previously attached client (if any) BEFORE connecting - the agent's pipe
    /// serves one connection at a time, so connecting the replacement before releasing the old
    /// one would deadlock on a same-pid reattach - then connects and checks the protocol
    /// version.
    /// </summary>
    /// <remarks>
    /// Two-phase failure contract, deliberately asymmetric because the previous client is only
    /// disposed partway through: a failed pid LOOKUP (<paramref name="pid"/> not among
    /// <see cref="AppCatalog.ListLive"/>) happens before the previous client is touched, so it
    /// preserves the current attachment untouched - a typo'd pid must not cost the session its
    /// existing app. Any failure AFTER that point - the connect itself fails, or the agent's
    /// protocol version does not match - happens only once the previous client has already been
    /// disposed, so it leaves the session detached; the next call reports not-attached (see
    /// <see cref="Require"/>).
    /// </remarks>
    /// <exception cref="McpException">
    /// <paramref name="pid"/> is not among the currently running/known apps, the agent's protocol
    /// version does not match this server's, or the session has been disposed.
    /// </exception>
    public async Task<CapabilitiesDto> AttachAsync(int pid, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                throw new McpException("The server is shutting down.");
            }

            var instance = AppCatalog.ListLive(DirectoryOverride).FirstOrDefault(i => i.Pid == pid);
            if (instance is null)
            {
                throw new McpException(
                    $"No running app with pid {pid}. Call list-apps to see running apps.");
            }

            if (_current is { } previous)
            {
                await previous.DisposeAsync().ConfigureAwait(false);
                _current = null;
            }

            var client = await AgentClient.ConnectAsync(instance, cancellationToken).ConfigureAwait(false);

            if (ProtocolInfo.DescribeMismatch(client.Capabilities.ProtocolVersion) is { } mismatch)
            {
                await client.DisposeAsync().ConfigureAwait(false);
                throw new McpException(mismatch);
            }

            _current = client;
            return client.Capabilities;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The currently attached client.</summary>
    /// <exception cref="McpException">No app is currently attached.</exception>
    public AgentClient Require()
        => _current ?? throw new McpException(
            "not-attached: call attach first; list-apps shows running apps.");

    /// <summary>
    /// Detaches only if <paramref name="client"/> is still the published <see cref="Current"/> -
    /// the failure path of a tool call that raced a reattach must not dispose the replacement
    /// that already took its place.
    /// </summary>
    public async ValueTask DetachIfCurrentAsync(AgentClient client)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!ReferenceEquals(_current, client))
            {
                return;
            }

            _current = null;
            await client.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Detaches unconditionally: disposes the current client (if any) and clears it. Idempotent.</summary>
    public async ValueTask DetachAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_current is { } previous)
            {
                _current = null;
                await previous.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Detaches and marks the session shut down so every later <see cref="AttachAsync"/> fails
    /// fast with <c>"The server is shutting down."</c> instead of racing this dispose. Idempotent.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            if (_current is { } previous)
            {
                _current = null;
                await previous.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }

        // _gate is deliberately NOT disposed - same reasoning as AgentClient.DisposeAsync's
        // comment: a SemaphoreSlim holds no unmanaged resources unless something reads its
        // AvailableWaitHandle (this class never does), so skipping Dispose costs nothing. The
        // bug this fixes: disposing the gate here could still race an AttachAsync/
        // DetachIfCurrentAsync that was already queued behind it before this method ran - it
        // would acquire the (about-to-be-disposed) gate, do its work, and then its own
        // `finally { _gate.Release(); }` would throw ObjectDisposedException instead of the
        // clean "The server is shutting down." the _disposed check above now guarantees.
    }
}
