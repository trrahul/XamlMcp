namespace XamlMcp.Protocol;

/// <summary>Wire-contract versions; exact-match lockstep since agents and the server ship from one repo.</summary>
public static class ProtocolInfo
{
    /// <summary>Pipe JSON-RPC contract version; bumped only on breaking contract changes.</summary>
    public const int ProtocolVersion = 2;

    /// <summary>Discovery-file schema version.</summary>
    public const int DiscoverySchemaVersion = 1;

    /// <summary>Null when compatible; otherwise a message naming both versions and which side to update.</summary>
    public static string? DescribeMismatch(int agentProtocolVersion)
        => agentProtocolVersion == ProtocolVersion
            ? null
            : $"Agent speaks protocol v{agentProtocolVersion} but this server speaks " +
              $"v{ProtocolVersion}. " + (agentProtocolVersion < ProtocolVersion
                  ? "Update the app's XamlMcp agent package."
                  : "Update the server: dotnet tool update -g XamlMcp.Server.");
}
