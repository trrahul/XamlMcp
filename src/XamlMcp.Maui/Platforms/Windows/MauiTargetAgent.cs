using Microsoft.Maui.Controls;
using XamlMcp.Agent.Hosting;
using XamlMcp.Maui.Dispatch;
using XamlMcp.Maui.Nodes;

namespace XamlMcp.Maui;

internal static class MauiTargetAgent
{
    public static IMauiAgentServer Start(Application application)
    {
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
            => server.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
    }
}
