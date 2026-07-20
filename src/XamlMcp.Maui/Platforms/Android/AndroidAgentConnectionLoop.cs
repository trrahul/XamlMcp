using System.Net.Sockets;

namespace XamlMcp.Maui.Platforms.Android;

internal static class AndroidAgentConnectionLoop
{
    public static async Task RunAsync<TClient>(
        Func<CancellationToken, ValueTask<TClient>> acceptClient,
        Func<TClient, CancellationToken, Task> serveClient,
        Func<TClient, bool> trySetActiveClient,
        Action<TClient> clearActiveClient,
        CancellationToken stopping)
        where TClient : IDisposable
    {
        while (!stopping.IsCancellationRequested)
        {
            TClient client;
            try
            {
                client = await acceptClient(stopping).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested) { return; }
            catch (ObjectDisposedException) when (stopping.IsCancellationRequested) { return; }
            catch (SocketException) when (stopping.IsCancellationRequested) { return; }

            if (!trySetActiveClient(client))
            {
                client.Dispose();
                return;
            }

            try
            {
                using (client)
                {
                    await serveClient(client, stopping).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested) { return; }
            catch (SocketException) { continue; }
            catch (IOException) { continue; }
            catch (ObjectDisposedException) { continue; }
            finally
            {
                clearActiveClient(client);
            }
        }
    }
}
