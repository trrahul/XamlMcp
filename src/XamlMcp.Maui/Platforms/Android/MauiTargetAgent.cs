using Microsoft.Maui.Controls;
using XamlMcp.Maui.Composition;
using XamlMcp.Maui.Nodes;

namespace XamlMcp.Maui;

internal static class MauiTargetAgent
{
    public static void RecordServerFault()
        => Platforms.Android.AndroidMauiComposition.Journal.Record(
            "agent-server-failed", "/android/agent");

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
        public Task Completion => server.Completion;

        public void RefreshMainWindowTitle(string? title) { }

        public void Dispose()
            => server.Dispose();
    }
}
