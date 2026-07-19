using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using XamlMcp.Agent.Hosting;
using XamlMcp.WinUI.Dispatch;
using XamlMcp.WinUI.Windows;

namespace XamlMcp.WinUI;

/// <summary>Owns one WinUI inspection endpoint, explicit Window registry, and desktop host.</summary>
public sealed class WinUiXamlMcpSession : IAsyncDisposable
{
    private readonly WinUiDispatcher _dispatcher;
    private readonly WinUiWindowRegistry _windows;
    private readonly WinUiInspectorEndpoint _endpoint;
    private readonly DesktopAgentServerOptions? _options;
    private readonly Action? _onDisposed;
    private readonly object _stopGate = new();
    private readonly List<Task> _pendingStops = [];
    private DesktopAgentServer? _server;
    private int _disposed;

    internal WinUiXamlMcpSession(
        DispatcherQueue queue,
        WinUiInspectorEndpoint? endpoint,
        DesktopAgentServerOptions? options,
        Action? onDisposed = null)
    {
        DispatcherQueue = queue ?? throw new ArgumentNullException(nameof(queue));
        _options = options;
        _onDisposed = onDisposed;
        _dispatcher = new WinUiDispatcher(queue);
        _windows = new WinUiWindowRegistry(queue);
        _endpoint = endpoint ?? new WinUiInspectorEndpoint(_dispatcher, _windows);
        _windows.Changed += OnWindowsChanged;
    }

    /// <summary>The only DispatcherQueue accepted by this session.</summary>
    public DispatcherQueue DispatcherQueue { get; }

    internal bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <summary>Registers a Window and returns an idempotent token for explicit early removal.</summary>
    public IDisposable RegisterWindow(Window window)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        return _windows.Register(window);
    }

    /// <summary>Stops hosting, removes Window subscriptions, and permanently closes the session.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _dispatcher.RunAsync(() =>
        {
            _windows.Changed -= OnWindowsChanged;
            _windows.Clear();
            StopServer();
            return true;
        }).ConfigureAwait(false);

        Task[] pending;
        lock (_stopGate)
        {
            pending = _pendingStops.ToArray();
        }
        await Task.WhenAll(pending).ConfigureAwait(false);
        _onDisposed?.Invoke();
    }

    private void OnWindowsChanged(object? sender, EventArgs args)
    {
        _ = sender;
        _ = args;
        if (IsDisposed)
        {
            return;
        }

        if (_windows.Roots.Count == 0)
        {
            StopServer();
            return;
        }

        _server ??= DesktopAgentServer.Start(_endpoint, _options);
        _server.RefreshMainWindowTitle(_windows.PrimaryWindow?.Title);
    }

    private void StopServer()
    {
        if (_server is not { } server)
        {
            return;
        }

        _server = null;
        var stop = server.DisposeAsync().AsTask();
        lock (_stopGate)
        {
            _pendingStops.Add(stop);
        }
        _ = stop.ContinueWith(
            completed =>
            {
                _ = completed.Exception;
                lock (_stopGate)
                {
                    _pendingStops.Remove(stop);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }
}
