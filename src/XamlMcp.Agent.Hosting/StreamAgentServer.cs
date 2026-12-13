namespace XamlMcp.Agent.Hosting;

/// <summary>Runs the shared authenticated JSON-RPC protocol over an already-connected stream.</summary>
public static class StreamAgentServer
{
    /// <summary>Serves one connection until peer disconnect, fatal input, or cancellation, then disposes the stream so the peer observes the closed session.</summary>
    public static Task RunConnectionAsync(
        Stream stream,
        IAgentEndpoint endpoint,
        StreamAgentServerOptions options,
        CancellationToken cancellationToken = default)
    {
        return RunConnectionAsync(stream, endpoint, options, cancellationToken, leaveOpen: false);
    }

    // The Unix desktop listener owns its reusable pipe; other transports keep the public
    // close-on-session-end contract so their peers observe EOF after a fatal request.
    internal static Task RunConnectionAsync(
        Stream stream,
        IAgentEndpoint endpoint,
        StreamAgentServerOptions options,
        CancellationToken cancellationToken,
        bool leaveOpen)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrEmpty(options.Token))
        {
            throw new ArgumentException("The agent token must not be empty.", nameof(options));
        }
        if (!stream.CanRead || !stream.CanWrite)
        {
            throw new ArgumentException("The agent stream must be readable and writable.", nameof(stream));
        }

        return new AuthenticatedAgentConnection(stream, endpoint, options, leaveOpen)
            .RunAsync(cancellationToken);
    }
}
