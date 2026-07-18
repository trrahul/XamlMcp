namespace XamlMcp.Driver.Contracts;

/// A driver-layer failure identified by an error slug (see the driver plan's Global Constraints slug list).
public sealed class DriverException(string slug, string message) : Exception(message)
{
    /// <summary>The kebab-case error slug the server prefixes onto the McpException message.</summary>
    public string Slug { get; } = slug;
}
