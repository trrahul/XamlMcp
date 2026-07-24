using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using XamlMcp.Agent.Hosting;
using XamlMcp.Avalonia.Compat;
using XamlMcp.Avalonia.Dispatch;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Observation;

namespace XamlMcp.Avalonia;

/// <summary>Dev-gated attach entry points for Application (Release-excluded) and AppBuilder (needs XAML_MCP=1).</summary>
public static class AttachExtensions
{
    private static readonly object s_gate = new();
    private static DesktopAgentServer? s_server;

    /// <summary>Attaches the inspector; disappears from the consumer's Release builds at the call site.</summary>
    // [Conditional("DEBUG")], not #if DEBUG - a preprocessor check here would gate on this
    // package's own pack-time configuration, not the consumer's build configuration.
    [Conditional("DEBUG")]
    public static void AttachXamlMcp(this Application application)
        => AttachCore();

    /// <summary>Fluent attach for AppBuilder chains; no-ops unless XAML_MCP=1 is set at launch.</summary>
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
            var journal = new TopLevelJournal();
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
                journal,
                new UiDispatcher());
            s_server = DesktopAgentServer.Start(service);

            // AttachCore runs before the classic desktop lifetime creates MainWindow, so the title
            // can't be read yet; posting at Background priority defers the read until it exists (or leaves the title null harmlessly).
            Dispatcher.UIThread.Post(
                () => s_server?.RefreshMainWindowTitle(
                    (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
                        ?.MainWindow?.Title),
                DispatcherPriority.Background);

            AppDomain.CurrentDomain.ProcessExit += static (_, _) =>
            {
                if (s_server is { } server)
                {
                    // Best-effort graceful shutdown so the discovery file is deleted.
                    server.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
                }
            };
        }
    }
}
