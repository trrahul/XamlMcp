using ModelContextProtocol;
using XamlMcp.Driver.Contracts;
using XamlMcp.Protocol;

namespace XamlMcp.Server;

/// <summary>The one attached-app handle: a single, possibly-null AgentClient guarded by one async gate.</summary>
public sealed class AgentSession : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly IDriverHost _driver;

    // volatile: read lock-free here and in Require while writes happen only under _gate - do
    // not remove it just because writes are already gated, or reads can observe a stale value.
    private volatile AgentClient? _current;

    /// <summary>Set only under <see cref="_gate"/>; safe as a plain <c>bool</c>.</summary>
    private bool _disposed;

    /// <summary>Creates a detached session; directoryOverride overrides the discovery directory used.</summary>
    public AgentSession(string? directoryOverride = null, IDriverHost? driver = null)
    {
        DirectoryOverride = directoryOverride;
        _driver = driver ?? new NullDriverHost("no driver configured");
    }

    /// <summary>The discovery directory override passed to the constructor, if any.</summary>
    public string? DirectoryOverride { get; }

    /// <summary>The currently attached client, or null if the session is detached.</summary>
    public AgentClient? Current => _current;

    /// <summary>Attaches to pid, replacing a previously attached client; a failed lookup leaves it untouched.</summary>
    /// <exception cref="McpException">Unknown pid, mismatched protocol version, or the session is disposed.</exception>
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

            // The agent's pipe serves one connection at a time: connecting the replacement
            // before releasing the old one would deadlock on a same-pid reattach.
            if (_current is { } previous)
            {
                await previous.DisposeAsync().ConfigureAwait(false);
                _current = null;
                _driver.OnDetached();
            }

            var client = await AgentClient.ConnectAsync(instance, cancellationToken).ConfigureAwait(false);

            if (ProtocolInfo.DescribeMismatch(client.Capabilities.ProtocolVersion) is { } mismatch)
            {
                await client.DisposeAsync().ConfigureAwait(false);
                throw new McpException(mismatch);
            }

            _current = client;
            _driver.OnAttached(instance.Pid, instance.ProcessStartedUtc);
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

    /// <summary>Detaches only if <paramref name="client"/> is still the published <see cref="Current"/>.</summary>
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
            _driver.OnDetached();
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
                _driver.OnDetached();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Detaches and marks the session shut down so later attach calls fail fast.</summary>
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
                _driver.OnDetached();
            }
        }
        finally
        {
            _gate.Release();
        }

        // _gate is deliberately not disposed: a queued Attach/DetachIfCurrent could still acquire
        // it after disposal, throwing ObjectDisposedException instead of the clean shutdown error.
    }
}
