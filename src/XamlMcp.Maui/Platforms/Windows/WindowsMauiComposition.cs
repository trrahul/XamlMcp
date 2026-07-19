using XamlMcp.Maui.Composition;

namespace XamlMcp.Maui.Platforms.Windows;

/// <summary>Process-scoped Windows services selected by the Windows target.</summary>
internal static class WindowsMauiComposition
{
    public static WindowsMauiPlatformJournal Journal { get; } = new();
    public static WindowsMauiWindowRegistry Windows { get; } = new(Journal);

    private static readonly WindowsMauiViewResolver s_resolver = new(Windows);
    private static readonly WindowsMauiScreenshotBackend s_screenshot = new(Windows);
    private static readonly WindowsMauiInputBackend s_input = new(Windows, Journal);
    private static readonly WindowsMauiActionBackend s_action = new();
    private static readonly WindowsMauiPackagedFileBackend s_files = new();

    public static MauiPlatformServices Services { get; } = new(
        s_resolver,
        s_screenshot,
        s_input,
        s_action,
        s_files,
        Journal,
        PackagedFilesAvailable: true,
        ScreenshotAvailable: true,
        InputAvailable: true,
        PlatformActionsAvailable: true);
}
