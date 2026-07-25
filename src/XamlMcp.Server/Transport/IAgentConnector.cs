namespace XamlMcp.Server.Transport;

/// <summary>Creates one authenticated agent transport without exposing endpoint credentials.</summary>
internal interface IAgentConnector
{
    /// <summary>Whether the selected agent is a process on this Windows host.</summary>
    bool IsLocalWindowsProcess { get; }

    /// <summary>Connects and returns a caller-owned duplex stream.</summary>
    ValueTask<Stream> ConnectAsync(CancellationToken cancellationToken);
}
