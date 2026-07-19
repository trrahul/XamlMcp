using Microsoft.Maui.Hosting;
using Microsoft.Maui.LifecycleEvents;
using XamlMcp.Maui.Platforms.Windows;

namespace XamlMcp.Maui;

internal static class MauiTargetLifecycle
{
    public static void Configure(MauiAppBuilder builder)
        => WindowsMauiLifecycle.Configure(builder);
}
