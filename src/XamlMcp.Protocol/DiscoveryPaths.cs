namespace XamlMcp.Protocol;

/// <summary>
/// The one discovery-file directory resolution both sides of the pipe must agree on (design
/// §4/§9): the agent writes its instance file here, the MCP server enumerates it here. Moved out
/// of <c>XamlMcp.Avalonia.Hosting.DiscoveryFile</c> (which still exposes the same method as a
/// thin delegation) so the framework-neutral <c>XamlMcp.Server</c> project can resolve it without
/// depending on Avalonia.
/// </summary>
public static class DiscoveryPaths
{
    /// <summary>
    /// Resolves the instances directory: explicit override, then the
    /// <c>XAML_MCP_DIR</c> environment variable, then the default under
    /// LocalApplicationData.
    /// </summary>
    public static string ResolveDirectory(string? directoryOverride = null)
        => directoryOverride
           ?? Environment.GetEnvironmentVariable("XAML_MCP_DIR")
           ?? Path.Combine(
               Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
               "XamlMcp",
               "instances");
}
