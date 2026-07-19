using System.Net;
using System.Net.Sockets;
using Microsoft.Maui.Storage;
using XamlMcp.Agent.Hosting;

namespace XamlMcp.Maui.Platforms.Android;

/// <summary>Hosts one authenticated client at a time on device loopback.</summary>
internal sealed class AndroidMauiAgentServer : IAsyncDisposable
{
    private readonly IAgentEndpoint _endpoint;
    private readonly TcpListener _listener;
    private readonly AndroidDescriptorStore _descriptorStore;
    private readonly CancellationTokenSource _stopping = new();
    private readonly string _token;
    private readonly Task _acceptLoop;
    private int _disposed;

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
        _acceptLoop = Task.Run(() => AcceptLoopAsync(_stopping.Token));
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

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) { return; }
        _stopping.Cancel();
        _listener.Stop();
        try { await _acceptLoop.ConfigureAwait(false); }
        catch (Exception) { }
        finally
        {
            _descriptorStore.Dispose();
            _stopping.Dispose();
        }
    }

    private async Task AcceptLoopAsync(CancellationToken stopping)
    {
        while (!stopping.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(stopping).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) when (stopping.IsCancellationRequested) { return; }

            using (client)
            {
                client.NoDelay = true;
                await StreamAgentServer.RunConnectionAsync(
                    client.GetStream(),
                    _endpoint,
                    new StreamAgentServerOptions { Token = _token },
                    stopping).ConfigureAwait(false);
            }
        }
    }
}
