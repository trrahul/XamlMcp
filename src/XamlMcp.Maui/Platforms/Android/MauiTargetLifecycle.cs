using Microsoft.Maui.Hosting;
using XamlMcp.Maui.Platforms.Android;

namespace XamlMcp.Maui;

internal static class MauiTargetLifecycle
{
    public static void Configure(MauiAppBuilder builder)
        => AndroidMauiLifecycle.Configure(builder);
}
