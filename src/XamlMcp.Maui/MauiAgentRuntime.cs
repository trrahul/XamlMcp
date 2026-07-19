#if WINDOWS
using Microsoft.Maui.Controls;
using XamlMcp.Agent.Hosting;
using XamlMcp.Maui.Dispatch;
using XamlMcp.Maui.Nodes;

namespace XamlMcp.Maui;

internal static class MauiAgentRuntime
{
    private static readonly MauiAgentLifetime s_lifetime = new(
        StartServer,
        static () => Application.Current?.Windows.FirstOrDefault()?.Title,
        static cleanup => AppDomain.CurrentDomain.ProcessExit += (_, _) => cleanup());

    public static void EnsureStarted() => s_lifetime.EnsureStarted();

    private static IMauiAgentServer StartServer()
    {
        var application = Application.Current
            ?? throw new InvalidOperationException(
                "UseXamlMcp requires an initialized MAUI Application.");
        var dispatcher = application.Dispatcher
            ?? throw new InvalidOperationException(
                "UseXamlMcp requires an initialized MAUI dispatcher.");
        var endpoint = new MauiInspectorEndpoint(
            new MauiDispatcher(dispatcher),
            new MauiRootsProvider(application),
            () => application.Resources);
        return new DesktopMauiAgentServer(DesktopAgentServer.Start(endpoint));
    }

    private sealed class DesktopMauiAgentServer(DesktopAgentServer server) : IMauiAgentServer
    {
        public void RefreshMainWindowTitle(string? title) => server.RefreshMainWindowTitle(title);

        public void Dispose()
        {
            server.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
        }
    }
}
#endif
