using Microsoft.Maui.Controls;
using XamlMcp.Agent.Hosting;
using XamlMcp.Maui.Dispatch;
using XamlMcp.Maui.Nodes;

namespace XamlMcp.Maui;

internal static class MauiTargetAgent
{
    public static void RecordServerFault() { }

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
        private readonly TaskCompletionSource _completion = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Completion => _completion.Task;

        public void RefreshMainWindowTitle(string? title) => server.RefreshMainWindowTitle(title);

        public void Dispose()
        {
            try { server.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2)); }
            finally { _completion.TrySetResult(); }
        }
    }
}
