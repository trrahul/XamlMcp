using Microsoft.Maui.Hosting;

namespace XamlMcp.Maui;

/// <summary>Registers the MAUI development inspector for the current target.</summary>
public static class MauiAgentBuilderExtensions
{
    /// <summary>Registers the inspector for the current target; call this only inside a DEBUG block.</summary>
    public static MauiAppBuilder UseXamlMcp(this MauiAppBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        MauiTargetLifecycle.Configure(builder);
        return builder;
    }
}
