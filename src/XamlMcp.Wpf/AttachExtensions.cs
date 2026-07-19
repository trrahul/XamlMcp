using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using XamlMcp.Agent.Hosting;
using XamlMcp.Wpf.Dispatch;
using XamlMcp.Wpf.Nodes;

namespace XamlMcp.Wpf;

/// <summary>Debug-only attachment entry point for modern .NET WPF applications.</summary>
public static class AttachExtensions
{
    private static readonly object s_gate = new();
    private static DesktopAgentServer? s_server;
    private static bool s_processCleanupRegistered;

    /// <summary>Attaches the WPF inspector; the consumer's Release call site is omitted.</summary>
    [Conditional("DEBUG")]
    public static void AttachXamlMcp(this Application application)
    {
        ArgumentNullException.ThrowIfNull(application);
        if (application.Dispatcher.HasShutdownStarted || application.Dispatcher.HasShutdownFinished)
        {
            throw new InvalidOperationException("Cannot attach XamlMcp to a shutting-down WPF application.");
        }

        lock (s_gate)
        {
            if (s_server is not null)
            {
                return;
            }

            var endpoint = new WpfInspectorEndpoint(
                new WpfDispatcher(application.Dispatcher),
                new WpfRootsProvider(application));
            s_server = DesktopAgentServer.Start(endpoint);
            application.Exit += static (_, _) => DisposeServer();
            if (!s_processCleanupRegistered)
            {
                AppDomain.CurrentDomain.ProcessExit += static (_, _) => DisposeServer();
                s_processCleanupRegistered = true;
            }

            _ = application.Dispatcher.BeginInvoke(
                DispatcherPriority.Background,
                () => CurrentServer()?.RefreshMainWindowTitle(application.MainWindow?.Title));
        }
    }

    private static DesktopAgentServer? CurrentServer()
    {
        lock (s_gate)
        {
            return s_server;
        }
    }

    private static void DisposeServer()
    {
        DesktopAgentServer? server;
        lock (s_gate)
        {
            server = s_server;
            s_server = null;
        }

        if (server is not null)
        {
            server.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
        }
    }
}
