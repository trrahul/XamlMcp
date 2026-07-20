using ModelContextProtocol;
using XamlMcp.Driver.Contracts;
using XamlMcp.Protocol;
using XamlMcp.Server.Catalog;

namespace XamlMcp.Server;

/// <summary>The one attached-app handle: a single, possibly-null AgentClient guarded by one async gate.</summary>
public sealed class AgentSession : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly IDriverHost _driver;
    private readonly CompositeAgentCatalog _catalog;

    // volatile: read lock-free here and in Require while writes happen only under _gate - do
    // not remove it just because writes are already gated, or reads can observe a stale value.
    private volatile AgentClient? _current;
    private AgentCatalogItem? _currentItem;

    /// <summary>Set only under <see cref="_gate"/>; safe as a plain <c>bool</c>.</summary>
    private bool _disposed;

    /// <summary>Creates a detached session; directoryOverride overrides the discovery directory used.</summary>
    public AgentSession(string? directoryOverride = null, IDriverHost? driver = null)
    {
        DirectoryOverride = directoryOverride;
        _driver = driver ?? new NullDriverHost("no driver configured");
        _catalog = new CompositeAgentCatalog([
            new DesktopDiscoveryCatalogSource(directoryOverride),
        ]);
    }

    internal AgentSession(CompositeAgentCatalog catalog, IDriverHost? driver = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _driver = driver ?? new NullDriverHost("no driver configured");
    }

    /// <summary>The discovery directory override passed to the constructor, if any.</summary>
    public string? DirectoryOverride { get; }

    /// <summary>The currently attached client, or null if the session is detached.</summary>
    public AgentClient? Current => _current;

    internal ValueTask<IReadOnlyList<AgentCatalogItem>> ListAppsAsync(
        CancellationToken cancellationToken = default)
        => _catalog.ListAsync(cancellationToken);

    /// <summary>Attaches to pid, replacing a previously attached client; a failed lookup leaves it untouched.</summary>
    /// <exception cref="McpException">Unknown pid, mismatched protocol version, or the session is disposed.</exception>
    public async Task<CapabilitiesDto> AttachAsync(int pid, CancellationToken cancellationToken = default)
        => await AttachAsync(new AttachSelector(null, pid), cancellationToken).ConfigureAwait(false);

    /// <summary>Attaches by opaque instance id from list-apps.</summary>
    public async Task<CapabilitiesDto> AttachAsync(
        string instanceId,
        CancellationToken cancellationToken = default)
        => await AttachAsync(new AttachSelector(instanceId, null), cancellationToken).ConfigureAwait(false);

    internal async Task<CapabilitiesDto> AttachAsync(
        AttachSelector selector,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selector);
        if ((selector.InstanceId is null) == (selector.Pid is null)
            || (selector.InstanceId is not null && string.IsNullOrWhiteSpace(selector.InstanceId)))
        {
            throw new McpException("Attach requires exactly one of instanceId or pid.");
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                throw new McpException("The server is shutting down.");
            }

            var items = await _catalog.ListAsync(cancellationToken).ConfigureAwait(false);
            AgentCatalogItem? item;
            if (selector.InstanceId is { } instanceId)
            {
                item = items.FirstOrDefault(candidate =>
                    string.Equals(candidate.InstanceId, instanceId, StringComparison.Ordinal));
            }
            else
            {
                var matches = items.Where(candidate => candidate.LocalProcessId == selector.Pid).ToArray();
                if (matches.Length > 1)
                {
                    throw new McpException(
                        $"More than one running app has pid {selector.Pid}; attach by instanceId.");
                }
                item = matches.SingleOrDefault();
            }

            if (item is null)
            {
                var selected = selector.InstanceId is { } missingId
                    ? $"instanceId '{missingId}'"
                    : $"pid {selector.Pid}";
                throw new McpException(
                    $"No running app with {selected}. Call list-apps to see running apps.");
            }

            // The agent's pipe serves one connection at a time: connecting the replacement
            // before releasing the old one would deadlock on a same-pid reattach.
            var detachedPrevious = await DetachCurrentLockedAsync().ConfigureAwait(false);

            var client = await AgentClient.ConnectAsync(
                item.Connector,
                item.Token,
                $"agent '{item.InstanceId}'",
                cancellationToken).ConfigureAwait(false);

            if (ProtocolInfo.DescribeMismatch(client.Capabilities.ProtocolVersion) is { } mismatch)
            {
                await client.DisposeAsync().ConfigureAwait(false);
                throw new McpException(mismatch);
            }

            _current = client;
            _currentItem = item;
            if (item.Connector.IsLocalWindowsProcess
                && item.LocalProcessId is { } localPid
                && item.LocalProcessStartedUtc is { } localStarted)
            {
                _driver.OnAttached(localPid, localStarted);
            }
            else if (!detachedPrevious)
            {
                _driver.OnDetached();
            }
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

            await DetachCurrentLockedAsync().ConfigureAwait(false);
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
            await DetachCurrentLockedAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    // Caller must hold _gate: clears the published client, disposes it, and notifies the driver.
    private async ValueTask<bool> DetachCurrentLockedAsync()
    {
        if (_current is { } previous)
        {
            _current = null;
            _currentItem = null;
            await previous.DisposeAsync().ConfigureAwait(false);
            _driver.OnDetached();
            return true;
        }
        return false;
    }

    /// <summary>Detaches and marks the session shut down so later attach calls fail fast.</summary>
    public async ValueTask DisposeAsync()
    {
        var disposeCatalog = false;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            await DetachCurrentLockedAsync().ConfigureAwait(false);
            disposeCatalog = true;
        }
        finally
        {
            _gate.Release();
        }

        if (disposeCatalog)
        {
            await _catalog.DisposeAsync().ConfigureAwait(false);
        }

        // _gate is deliberately not disposed: a queued Attach/DetachIfCurrent could still acquire
        // it after disposal, throwing ObjectDisposedException instead of the clean shutdown error.
    }
}
