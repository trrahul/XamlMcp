using Microsoft.Maui.Hosting;
using Microsoft.Maui.LifecycleEvents;

namespace XamlMcp.Maui;

internal static class MauiTargetLifecycle
{
    public static void Configure(MauiAppBuilder builder)
        => builder.ConfigureLifecycleEvents(events => events.AddWindows(windows =>
            windows.OnWindowCreated(static _ => MauiAgentRuntime.EnsureStarted())));
}
