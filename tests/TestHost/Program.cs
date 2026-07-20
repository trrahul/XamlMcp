using Avalonia;
using Avalonia.Headless;
using Avalonia.Skia;
using XamlMcp.Avalonia;

namespace TestHost;

/// <summary>Entry point for a standalone process that live end-to-end tests attach the inspector to.
/// <c>--headless</c> uses real Skia rendering, not the blank stub, so screenshots capture actual pixels.</summary>
public static class Program
{
    public static void Main(string[] args) => BuildAvaloniaApp(args).StartWithClassicDesktopLifetime(args);

    private static AppBuilder BuildAvaloniaApp(string[] args)
    {
        var builder = AppBuilder.Configure<TestHostApp>();

        builder = args.Contains("--headless")
            ? builder.UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            : builder.UsePlatformDetect();

        return builder.AttachXamlMcp();
    }
}
