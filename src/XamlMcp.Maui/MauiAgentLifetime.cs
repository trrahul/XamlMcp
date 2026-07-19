namespace XamlMcp.Maui;

internal interface IMauiAgentServer : IDisposable
{
    void RefreshMainWindowTitle(string? title);
}

internal sealed class MauiAgentLifetime(
    Func<IMauiAgentServer> startServer,
    Func<string?> getMainWindowTitle,
    Action<Action> registerProcessCleanup)
{
    private readonly object _gate = new();
    private IMauiAgentServer? _server;
    private bool _processCleanupRegistered;

    public void EnsureStarted()
    {
        lock (_gate)
        {
            _server ??= startServer();
            if (!_processCleanupRegistered)
            {
                registerProcessCleanup(DisposeServer);
                _processCleanupRegistered = true;
            }

            _server.RefreshMainWindowTitle(getMainWindowTitle());
        }
    }

    public void Stop() => DisposeServer();

    private void DisposeServer()
    {
        IMauiAgentServer? server;
        lock (_gate)
        {
            server = _server;
            _server = null;
        }

        server?.Dispose();
    }
}
