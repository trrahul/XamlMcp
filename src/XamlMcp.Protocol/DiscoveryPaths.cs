namespace XamlMcp.Protocol;

/// <summary>The one discovery-file directory both the agent and server must agree on.</summary>
public static class DiscoveryPaths
{
    /// <summary>Resolves the instance directory: explicit override, then XAML_MCP_DIR, then the OS default.</summary>
    public static string ResolveDirectory(string? directoryOverride = null)
        => directoryOverride
           ?? Environment.GetEnvironmentVariable("XAML_MCP_DIR")
           ?? Path.Combine(
               Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
               "XamlMcp",
               "instances");
}
