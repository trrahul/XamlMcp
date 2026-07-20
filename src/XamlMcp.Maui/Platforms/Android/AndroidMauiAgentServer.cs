using System.Net;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using Microsoft.Maui.Storage;
using XamlMcp.Agent.Hosting;

namespace XamlMcp.Maui.Platforms.Android;

/// <summary>Hosts one authenticated client at a time on device loopback.</summary>
internal sealed class AndroidMauiAgentServer : IDisposable, IAsyncDisposable
{
    private readonly IAgentEndpoint _endpoint;
    private readonly TcpListener _listener;
    private readonly AndroidDescriptorStore _descriptorStore;
    private readonly CancellationTokenSource _stopping = new();
    private readonly TaskCompletionSource _stopRequested = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object _clientGate = new();
    private readonly string _token;
    private readonly Task _acceptLoop;
    private readonly Task _shutdown;
    private readonly Task _cleanup;
    private readonly AndroidAgentServerTeardown _teardown;
    private TcpClient? _activeClient;

    public Task Completion => _shutdown;

    private AndroidMauiAgentServer(
        IAgentEndpoint endpoint,
        TcpListener listener,
        AndroidDescriptorStore descriptorStore,
        string token)
    {
        _endpoint = endpoint;
        _listener = listener;
        _descriptorStore = descriptorStore;
        _token = token;
        _teardown = new AndroidAgentServerTeardown(
            _stopping.Cancel,
            _listener.Stop,
            DisposeActiveClient,
            _descriptorStore.Dispose,
            () => _stopRequested.TrySetResult());
        _acceptLoop = Task.Run(() => AndroidAgentConnectionLoop.RunAsync(
            stopping => _listener.AcceptTcpClientAsync(stopping),
            ServeClientAsync,
            TrySetActiveClient,
            ClearActiveClient,
            _stopping.Token));
        _shutdown = CompleteShutdownAsync();
        _cleanup = AndroidAgentServerCleanup.RunAsync(
            _shutdown,
            _stopRequested.Task,
            _stopping.Dispose);
    }

    public static AndroidMauiAgentServer Start(IAgentEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        var listener = new TcpListener(IPAddress.Loopback, 0);
        AndroidDescriptorStore? store = null;
        try
        {
            listener.Start(backlog: 1);
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var capabilities = endpoint.BuildCapabilities();
            var descriptor = AndroidAgentDescriptor.Create(
                port,
                global::Android.OS.Process.MyPid(),
                AndroidAgentDescriptor.ReadCurrentProcessStartMarker(),
                capabilities.FrameworkId,
                capabilities.FrameworkVersion);
            store = new AndroidDescriptorStore(FileSystem.AppDataDirectory);
            store.Write(descriptor);
            return new AndroidMauiAgentServer(endpoint, listener, store, descriptor.Token);
        }
        catch
        {
            listener.Stop();
            store?.Dispose();
            throw;
        }
    }

    public void Dispose()
        => _teardown.Dispose();

    public async ValueTask DisposeAsync()
    {
        Exception? teardownFailure = null;
        try { Dispose(); }
        catch (Exception exception) { teardownFailure = exception; }

        await _cleanup.ConfigureAwait(false);
        if (teardownFailure is not null)
        {
            ExceptionDispatchInfo.Capture(teardownFailure).Throw();
        }
    }

    private void DisposeActiveClient()
    {
        TcpClient? activeClient;
        lock (_clientGate)
        {
            activeClient = _activeClient;
            _activeClient = null;
        }
        activeClient?.Dispose();
    }

    private bool TrySetActiveClient(TcpClient client)
    {
        lock (_clientGate)
        {
            if (_teardown.IsDisposed)
            {
                return false;
            }
            _activeClient = client;
            return true;
        }
    }

    private async Task ServeClientAsync(TcpClient client, CancellationToken stopping)
    {
        client.NoDelay = true;
        await StreamAgentServer.RunConnectionAsync(
            client.GetStream(),
            _endpoint,
            new StreamAgentServerOptions { Token = _token },
            stopping).ConfigureAwait(false);
    }

    private void ClearActiveClient(TcpClient client)
    {
        lock (_clientGate)
        {
            if (ReferenceEquals(_activeClient, client)) { _activeClient = null; }
        }
    }

    private async Task CompleteShutdownAsync()
    {
        try { await _acceptLoop.ConfigureAwait(false); }
        catch
        {
            try { Dispose(); }
            catch
            {
                // Completion must retain the accept-loop failure, not a later teardown failure.
            }
            throw;
        }
    }

}
