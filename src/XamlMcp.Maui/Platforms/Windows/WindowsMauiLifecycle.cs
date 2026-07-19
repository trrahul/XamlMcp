using Microsoft.Maui.Hosting;
using Microsoft.Maui.LifecycleEvents;

namespace XamlMcp.Maui.Platforms.Windows;

/// <summary>Registers live WinUI windows and starts the named-pipe agent idempotently.</summary>
internal static class WindowsMauiLifecycle
{
    public static void Configure(MauiAppBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ConfigureLifecycleEvents(events => events.AddWindows(windows => windows
            .OnWindowCreated(window =>
            {
                WindowsMauiComposition.Windows.Register(window);
                MauiAgentRuntime.EnsureStarted();
            })
            .OnActivated((window, _) =>
            {
                WindowsMauiComposition.Windows.Activated(window);
                MauiAgentRuntime.EnsureStarted();
            })
            .OnVisibilityChanged((window, args) =>
                WindowsMauiComposition.Windows.VisibilityChanged(window, args.Visible))
            .OnClosed((window, _) => WindowsMauiComposition.Windows.Unregister(window))));
    }
}
