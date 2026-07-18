using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using XamlMcp.Avalonia.Compat;
using XamlMcp.Avalonia.Dispatch;
using XamlMcp.Avalonia.Hosting;
using XamlMcp.Avalonia.Nodes;

namespace XamlMcp.Avalonia;

/// <summary>
/// Dev-gated attach entry points (design §5.2/§9). The <see cref="Application"/> overload is
/// compiled out of the consumer's Release builds; the <see cref="AppBuilder"/> overload is
/// inert unless <c>XAML_MCP=1</c> is set at launch. A plain <c>#if DEBUG</c>
/// inside this package would gate on our pack-time configuration and could never see the
/// consumer's build configuration at all.
/// </summary>
public static class AttachExtensions
{
    private static readonly object s_gate = new();
    private static InspectorServer? s_server;

    /// <summary>
    /// Attaches the inspector. <c>[Conditional("DEBUG")]</c>: the call disappears from the
    /// consumer's Release builds at their call site (which is why this overload returns void).
    /// </summary>
    [Conditional("DEBUG")]
    public static void AttachXamlMcp(this Application application)
        => AttachCore();

    /// <summary>
    /// Fluent attach for AppBuilder chains. Cannot be [Conditional], so it no-ops unless the
    /// <c>XAML_MCP=1</c> environment variable is set at launch.
    /// </summary>
    public static AppBuilder AttachXamlMcp(this AppBuilder builder)
    {
        if (Environment.GetEnvironmentVariable("XAML_MCP") != "1")
        {
            return builder;
        }

        return builder.AfterSetup(_ => AttachCore());
    }

    private static void AttachCore()
    {
        lock (s_gate)
        {
            if (s_server is not null)
            {
                return;
            }

            var popups = new PopupRegistry();
            var windows = (Application.Current?.ApplicationLifetime
                as IClassicDesktopStyleApplicationLifetime)?.Windows;
            if (windows is not null)
            {
                popups.Seed(windows);
            }

            var service = new InspectorService(
                AvaloniaCompat.Create(),
                new NodeRegistry(),
                new DesktopRootsProvider(popups),
                popups,
                new UiDispatcher());
            s_server = InspectorServer.Start(service);

            // AttachCore runs in AfterSetup, before the classic desktop lifetime has created its
            // MainWindow, so the title cannot be read yet. Posting at Background priority defers
            // the read until after normal startup has set MainWindow; if it never does (no
            // classic desktop lifetime, or no window), the title stays null harmlessly.
            Dispatcher.UIThread.Post(
                () => s_server?.RefreshMainWindowTitle(
                    (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
                        ?.MainWindow?.Title),
                DispatcherPriority.Background);

            AppDomain.CurrentDomain.ProcessExit += static (_, _) =>
            {
                if (s_server is { } server)
                {
                    // Best-effort graceful shutdown so the discovery file is deleted (§4).
                    server.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
                }
            };
        }
    }
}
