using ModelContextProtocol;

namespace XamlMcp.Server.Catalog;

/// <summary>Merges transport catalog sources and enforces globally unique opaque IDs.</summary>
internal sealed class CompositeAgentCatalog(IEnumerable<IAgentCatalogSource> sources) : IAsyncDisposable
{
    private readonly IReadOnlyList<IAgentCatalogSource> _sources =
        (sources ?? throw new ArgumentNullException(nameof(sources))).ToArray();

    public async ValueTask<IReadOnlyList<AgentCatalogItem>> ListAsync(
        CancellationToken cancellationToken)
    {
        var result = new List<AgentCatalogItem>();
        var instanceIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in _sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<AgentCatalogItem> items;
            try
            {
                items = await source.ListAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                continue;
            }
            foreach (var item in items)
            {
                if (string.IsNullOrWhiteSpace(item.InstanceId))
                {
                    throw new McpException("A catalog source returned an empty instance id.");
                }
                if (!instanceIds.Add(item.InstanceId))
                {
                    throw new McpException("A duplicate catalog instance id was returned.");
                }
                result.Add(item);
            }
        }
        return result;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }
        foreach (var source in _sources.OfType<IAsyncDisposable>())
        {
            await source.DisposeAsync().ConfigureAwait(false);
        }
    }

    private int _disposed;
}
