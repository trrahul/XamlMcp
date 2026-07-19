using Android.App;
using XamlMcp.Maui.Composition;
using XamlMcp.Maui.Platform;

namespace XamlMcp.Maui.Platforms.Android;

internal static class AndroidMauiComposition
{
    internal static AndroidMauiLifecyclePolicy<Activity> Activities { get; } = new();

    public static Activity? CurrentActivity => Activities.CurrentActivity;

    public static MauiPlatformServices Services => MauiUnavailablePlatform.Services;
}
