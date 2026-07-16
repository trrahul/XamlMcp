using Avalonia;
using Avalonia.Headless;
using AvaloniaAiInspector.Agent;

namespace TestHost;

/// <summary>Entry point for the live end-to-end fixture (design §11): a real, separate process
/// that <see cref="LiveAttachTests"/> launches, attaches the inspector to, and inspects over the
/// real named pipe. <c>--headless</c> selects the headless platform so it also runs under CI.</summary>
public static class Program
{
    public static void Main(string[] args) => BuildAvaloniaApp(args).StartWithClassicDesktopLifetime(args);

    private static AppBuilder BuildAvaloniaApp(string[] args)
    {
        var builder = AppBuilder.Configure<TestHostApp>();

        builder = args.Contains("--headless")
            ? builder.UseHeadless(new AvaloniaHeadlessPlatformOptions())
            : builder.UsePlatformDetect();

        return builder.AttachAiInspector();
    }
}
