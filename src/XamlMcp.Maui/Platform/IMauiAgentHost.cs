using XamlMcp.Agent.Hosting;

namespace XamlMcp.Maui.Platform;

/// <summary>Owns one target transport host without leaking its endpoint type into shared logic.</summary>
internal interface IMauiAgentHost : IAsyncDisposable
{
    ValueTask StartAsync(IAgentEndpoint endpoint, CancellationToken cancellationToken);
    void RefreshDisplayName(string? displayName);
}
