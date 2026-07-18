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
    private AgentClient? _current;
    private int _disposed;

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
    /// version. A failed attach leaves the session detached; the next call reports not-attached
    /// (see <see cref="Require"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="pid"/> is not among the currently running/known apps, or the agent's
    /// protocol version does not match this server's.
    /// M8 Task 3 will translate this to McpException at the tool layer.
    /// </exception>
    public async Task<CapabilitiesDto> AttachAsync(int pid, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var instance = AppCatalog.ListLive(DirectoryOverride).FirstOrDefault(i => i.Pid == pid);
            if (instance is null)
            {
                // M8 Task 3 will translate this to McpException at the tool layer.
                throw new InvalidOperationException(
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
                // M8 Task 3 will translate this to McpException at the tool layer.
                throw new InvalidOperationException(mismatch);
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
    /// <exception cref="InvalidOperationException">
    /// No app is currently attached.
    /// M8 Task 3 will translate this to McpException at the tool layer.
    /// </exception>
    public AgentClient Require()
        => _current ?? throw new InvalidOperationException(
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

    /// <summary>Detaches and releases the gate. Idempotent.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await DetachAsync().ConfigureAwait(false);
        _gate.Dispose();
    }
}
