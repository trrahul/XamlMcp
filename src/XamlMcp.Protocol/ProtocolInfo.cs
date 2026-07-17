namespace XamlMcp.Protocol;

/// <summary>
/// Wire-contract versions (amendment A1). Exact-match lockstep: agents and the MCP server
/// ship from one repo; there is no cross-version compatibility window.
/// </summary>
public static class ProtocolInfo
{
    /// <summary>Pipe JSON-RPC contract version; bumped only on breaking contract changes.</summary>
    public const int ProtocolVersion = 1;

    /// <summary>Discovery-file schema version.</summary>
    public const int DiscoverySchemaVersion = 1;

    /// <summary>
    /// Null when compatible; otherwise the actionable mismatch message (names both versions
    /// and which side to update) for the server's typed rejection error.
    /// </summary>
    public static string? DescribeMismatch(int agentProtocolVersion)
        => agentProtocolVersion == ProtocolVersion
            ? null
            : $"Agent speaks protocol v{agentProtocolVersion} but this server speaks " +
              $"v{ProtocolVersion}. " + (agentProtocolVersion < ProtocolVersion
                  ? "Update the app's XamlMcp agent package."
                  : "Update the server: dotnet tool update -g XamlMcp.Server.");
}
