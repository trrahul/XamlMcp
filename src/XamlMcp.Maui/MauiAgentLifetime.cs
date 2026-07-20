namespace XamlMcp.Maui;

internal interface IMauiAgentServer : IDisposable
{
    Task Completion { get; }
    void RefreshMainWindowTitle(string? title);
}

internal sealed class MauiAgentLifetime(
    Func<IMauiAgentServer> startServer,
    Func<string?> getMainWindowTitle,
    Action<Action> registerProcessCleanup,
    Action recordServerFault)
{
    private readonly object _gate = new();
    private IMauiAgentServer? _server;
    private bool _processCleanupRegistered;

    public void EnsureStarted()
    {
        var failed = DetachFaultedServer();
        if (failed is not null)
        {
            _ = failed.Completion.Exception;
            ReportServerFault(failed);
        }

        lock (_gate)
        {
            if (_server is null)
            {
                _server = startServer();
                ObserveCompletion(_server);
            }
            if (!_processCleanupRegistered)
            {
                registerProcessCleanup(DisposeServer);
                _processCleanupRegistered = true;
            }

            _server.RefreshMainWindowTitle(getMainWindowTitle());
        }
    }

    public void Stop() => DisposeServer();

    private IMauiAgentServer? DetachFaultedServer()
    {
        lock (_gate)
        {
            if (_server is not { Completion.IsFaulted: true } failed)
            {
                return null;
            }

            _server = null;
            return failed;
        }
    }

    private void ObserveCompletion(IMauiAgentServer server)
        => _ = ObserveCompletionAsync(server);

    private async Task ObserveCompletionAsync(IMauiAgentServer server)
    {
        // Never let an already-completed server re-enter EnsureStarted while it owns _gate.
        await Task.Yield();
        try
        {
            await server.Completion.ConfigureAwait(false);
        }
        catch
        {
            if (TryDetach(server))
            {
                ReportServerFault(server);
            }
        }
    }

    private bool TryDetach(IMauiAgentServer server)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_server, server))
            {
                return false;
            }

            _server = null;
            return true;
        }
    }

    private void ReportServerFault(IMauiAgentServer server)
    {
        try { recordServerFault(); }
        catch { }
        try { server.Dispose(); }
        catch { }
    }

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
