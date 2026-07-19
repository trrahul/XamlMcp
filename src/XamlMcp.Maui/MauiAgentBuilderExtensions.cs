using Microsoft.Maui.Hosting;
#if WINDOWS
using Microsoft.Maui.LifecycleEvents;
#endif

namespace XamlMcp.Maui;

/// <summary>Registers the Windows MAUI development inspector.</summary>
public static class MauiAgentBuilderExtensions
{
    /// <summary>
    /// Starts XamlMcp after the first Windows window exists. Keep this call inside the consumer's
    /// DEBUG compilation block.
    /// </summary>
    public static MauiAppBuilder UseXamlMcp(this MauiAppBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
#if WINDOWS
        builder.ConfigureLifecycleEvents(events => events.AddWindows(windows =>
            windows.OnWindowCreated(static _ => MauiAgentRuntime.EnsureStarted())));
#endif
        return builder;
    }
}
