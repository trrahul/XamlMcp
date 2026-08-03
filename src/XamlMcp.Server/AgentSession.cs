using ModelContextProtocol;
using XamlMcp.Driver.Contracts;
using XamlMcp.Protocol;
using XamlMcp.Server.Attachment;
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
    private ReplacementAnchor? _replacementAnchor;
    private long _attachmentRevision;

    /// <summary>Set only under <see cref="_gate"/>; safe as a plain <c>bool</c>.</summary>
    private bool _disposed;

    /// <summary>Creates a detached session; directoryOverride overrides the discovery directory used.</summary>
    public AgentSession(string? directoryOverride = null, IDriverHost? driver = null)
        : this(new CompositeAgentCatalog([new DesktopDiscoveryCatalogSource(directoryOverride)]), driver)
    {
    }

    internal AgentSession(CompositeAgentCatalog catalog, IDriverHost? driver = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _driver = driver ?? new NullDriverHost("no driver configured");
    }

    /// <summary>The currently attached client, or null if the session is detached.</summary>
    public AgentClient? Current => _current;

    internal ValueTask<IReadOnlyList<AgentCatalogItem>> ListAppsAsync(
        CancellationToken cancellationToken = default)
        => _catalog.ListAsync(cancellationToken);

    /// <summary>Attaches to pid, replacing a previously attached client; a failed lookup leaves it untouched.</summary>
    /// <exception cref="McpException">Unknown pid, mismatched protocol version, or the session is disposed.</exception>
    public async Task<CapabilitiesDto> AttachAsync(int pid, CancellationToken cancellationToken = default)
        => await AttachAsync(new AttachRequest(null, pid, false, null), cancellationToken).ConfigureAwait(false);

    /// <summary>Attaches by opaque instance id from list-apps.</summary>
    public async Task<CapabilitiesDto> AttachAsync(
        string instanceId,
        CancellationToken cancellationToken = default)
        => await AttachAsync(new AttachRequest(instanceId, null, false, null), cancellationToken).ConfigureAwait(false);

    internal async Task<CapabilitiesDto> AttachAsync(
        AttachSelector selector,
        CancellationToken cancellationToken = default)
        => await AttachAsync(
            new AttachRequest(selector.InstanceId, selector.Pid, false, null),
            cancellationToken).ConfigureAwait(false);

    internal async Task<CapabilitiesDto> AttachAsync(
        AttachRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var hasInstanceId = request.InstanceId is not null;
        var hasPid = request.Pid is not null;
        var validDirect = !request.WaitForReplacement
            && request.TimeoutMs is null
            && hasInstanceId != hasPid
            && (!hasInstanceId || !string.IsNullOrWhiteSpace(request.InstanceId));
        var validReplacement = request.WaitForReplacement
            && !hasInstanceId
            && !hasPid
            && (request.TimeoutMs is null or >= 1_000 and <= 45_000);
        if (!validDirect && !validReplacement)
        {
            throw ReplacementErrors.InvalidQuery(
                "Direct attach requires exactly one selector and no timeout; replacement attach " +
                "requires no selector and a timeout from 1000 to 45000 milliseconds.");
        }

        if (validReplacement)
        {
            return await AttachReplacementAsync(
                request.TimeoutMs ?? 20_000,
                cancellationToken).ConfigureAwait(false);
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
            if (request.InstanceId is { } instanceId)
            {
                item = items.FirstOrDefault(candidate =>
                    string.Equals(candidate.InstanceId, instanceId, StringComparison.Ordinal));
            }
            else
            {
                var matches = items.Where(candidate => candidate.LocalProcessId == request.Pid).ToArray();
                if (matches.Length > 1)
                {
                    throw new McpException(
                        $"More than one running app has pid {request.Pid}; attach by instanceId.");
                }
                item = matches.SingleOrDefault();
            }

            if (item is null)
            {
                var selected = request.InstanceId is { } missingId
                    ? $"instanceId '{missingId}'"
                    : $"pid {request.Pid}";
                throw new McpException(
                    $"No running app with {selected}. Call list-apps to see running apps.");
            }

            // The agent's pipe serves one connection at a time: connecting the replacement
            // before releasing the old one would deadlock on a same-pid reattach.
            _attachmentRevision++;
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
            _replacementAnchor = ReplacementAnchor.Create(item, items);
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
            return client.Capabilities with
            {
                Attachment = new AttachmentInfoDto(item.InstanceId, Replacement: false),
            };
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<CapabilitiesDto> AttachReplacementAsync(
        int timeoutMs,
        CancellationToken cancellationToken)
    {
        ReplacementAnchor anchor;
        long revision;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                throw ReplacementErrors.AttachmentChanged();
            }

            anchor = _replacementAnchor ?? throw ReplacementErrors.NoAnchor();
            revision = _attachmentRevision;
        }
        finally
        {
            _gate.Release();
        }

        var replacement = await new ReplacementAttacher(_catalog)
            .WaitAsync(anchor, timeoutMs, cancellationToken).ConfigureAwait(false);

        var gateHeld = false;
        var published = false;
        try
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            gateHeld = true;
            if (_disposed || revision != _attachmentRevision)
            {
                throw ReplacementErrors.AttachmentChanged();
            }

            var detachedPrevious = await DetachCurrentLockedAsync().ConfigureAwait(false);
            _current = replacement.Client;
            _currentItem = replacement.Item;
            _replacementAnchor = ReplacementAnchor.Create(
                replacement.Item,
                replacement.ObservedCatalog);
            _attachmentRevision++;
            published = true;
            if (replacement.Item.Connector.IsLocalWindowsProcess
                && replacement.Item.LocalProcessId is { } localPid
                && replacement.Item.LocalProcessStartedUtc is { } localStarted)
            {
                _driver.OnAttached(localPid, localStarted);
            }
            else if (!detachedPrevious)
            {
                _driver.OnDetached();
            }

            return replacement.Client.Capabilities with
            {
                Attachment = new AttachmentInfoDto(
                    replacement.Item.InstanceId,
                    Replacement: true),
            };
        }
        finally
        {
            if (gateHeld)
            {
                _gate.Release();
            }
            if (!published)
            {
                await replacement.Client.DisposeAsync().ConfigureAwait(false);
            }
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
            _attachmentRevision++;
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
            _replacementAnchor = null;
            _attachmentRevision++;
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
