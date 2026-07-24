using Avalonia;
using XamlMcp.Avalonia;

namespace AvaloniaAttachProbe;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .AttachXamlMcp()
            .StartWithClassicDesktopLifetime(args);
}
