using Microsoft.Maui.Hosting;

namespace XamlMcp.Maui;

/// <summary>Registers the MAUI development inspector for the current target.</summary>
public static class MauiAgentBuilderExtensions
{
    /// <summary>
    /// Registers the current target lifecycle. Keep this call inside the consumer's DEBUG block.
    /// </summary>
    public static MauiAppBuilder UseXamlMcp(this MauiAppBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        MauiTargetLifecycle.Configure(builder);
        return builder;
    }
}
