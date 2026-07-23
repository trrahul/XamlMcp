using Android.App;
using XamlMcp.Maui.Composition;
using XamlMcp.Maui.Platform;

namespace XamlMcp.Maui.Platforms.Android;

internal static class AndroidMauiComposition
{
    internal static AndroidMauiLifecyclePolicy<Activity> Activities { get; } = new();
    public static AndroidMauiPlatformJournal Journal { get; } = new();

    private static readonly AndroidMauiViewResolver s_resolver = new();
    private static readonly AndroidMauiScreenshotBackend s_screenshot = new();
    private static readonly AndroidMauiInputBackend s_input = new(Journal);
    private static readonly AndroidMauiActionBackend s_action = new();
    private static readonly AndroidMauiPackagedFileBackend s_files = new();

    public static Activity? CurrentActivity => Activities.CurrentActivity;

    public static MauiPlatformServices Services { get; } = CreateServices();

    private static MauiPlatformServices CreateServices()
    {
        var screenshotAvailable = OperatingSystem.IsAndroidVersionAtLeast(26);
        return new MauiPlatformServices(
            s_resolver,
            s_screenshot,
            s_input,
            s_action,
            s_files,
            Journal,
            PackagedFilesAvailable: true,
            ScreenshotAvailable: screenshotAvailable,
            InputAvailable: true,
            PlatformActionsAvailable: true);
    }
}
