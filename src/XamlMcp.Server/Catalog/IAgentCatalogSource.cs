namespace XamlMcp.Server.Catalog;

/// <summary>Discovers attachable agent instances from one transport.</summary>
internal interface IAgentCatalogSource
{
    /// <summary>Returns a current sanitized internal snapshot.</summary>
    ValueTask<IReadOnlyList<AgentCatalogItem>> ListAsync(CancellationToken cancellationToken);
}
