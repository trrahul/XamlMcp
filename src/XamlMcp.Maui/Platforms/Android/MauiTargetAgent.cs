using Microsoft.Maui.Controls;
using XamlMcp.Maui.Composition;
using XamlMcp.Maui.Nodes;

namespace XamlMcp.Maui;

internal static class MauiTargetAgent
{
    public static IMauiAgentServer Start(Application application)
    {
        var composition = MauiInspectorComposition.Create(
            new Platforms.Android.AndroidMauiDispatcher(),
            new MauiRootsProvider(application),
            () => application.Resources,
            Platforms.Android.AndroidMauiComposition.Services);
        var endpoint = new MauiInspectorEndpoint(composition);
        return new AndroidAgentServerAdapter(
            Platforms.Android.AndroidMauiAgentServer.Start(endpoint));
    }

    private sealed class AndroidAgentServerAdapter(
        Platforms.Android.AndroidMauiAgentServer server) : IMauiAgentServer
    {
        public void RefreshMainWindowTitle(string? title) { }

        public void Dispose()
            => server.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}
