using Avalonia;
using Avalonia.Headless;
using Avalonia.Skia;
using XamlMcp.Avalonia;

namespace SampleApp;

public static class Program
{
    public static void Main(string[] args) => BuildAvaloniaApp(args).StartWithClassicDesktopLifetime(args);

    private static AppBuilder BuildAvaloniaApp(string[] args)
    {
        var builder = AppBuilder.Configure<App>();

        // --headless exists so the repo's end-to-end suite can boot this sample without a
        // display; a real app does not need it - delete this branch and keep UsePlatformDetect.
        builder = args.Contains("--headless")
            ? builder.UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            : builder.UsePlatformDetect().WithInterFont();

        // Inert unless XAML_MCP=1 is set at launch (the README's dev-gating section
        // explains this and the [Conditional("DEBUG")] Application overload).
        return builder.AttachXamlMcp();
    }
}
