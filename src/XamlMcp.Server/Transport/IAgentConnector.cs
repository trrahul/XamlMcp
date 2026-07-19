namespace XamlMcp.Server.Transport;

/// <summary>Creates one authenticated agent transport without exposing endpoint credentials.</summary>
internal interface IAgentConnector
{
    /// <summary>Stable transport kind used for internal policy decisions.</summary>
    string Kind { get; }

    /// <summary>Whether the selected agent is a process on this Windows host.</summary>
    bool IsLocalWindowsProcess { get; }

    /// <summary>Connects and returns a caller-owned duplex stream.</summary>
    ValueTask<Stream> ConnectAsync(CancellationToken cancellationToken);
}
