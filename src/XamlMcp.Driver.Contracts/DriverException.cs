namespace XamlMcp.Driver.Contracts;

/// A driver-layer failure identified by an error slug.
public sealed class DriverException(string slug, string message) : Exception(message)
{
    /// <summary>The kebab-case error slug.</summary>
    public string Slug { get; } = slug;
}
