using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Agent.Hosting;

/// <summary>The named-pipe JSON-RPC host, with per-launch token auth and one session at a time.</summary>
public sealed class DesktopAgentServer : IAsyncDisposable
{
    private readonly IAgentEndpoint _endpoint;
    private readonly StreamAgentServerOptions _connectionOptions;
    private readonly DiscoveryFile _discovery;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _acceptLoop;
    private DiscoveryInstanceDto _instance;
    private int _disposed;

    private DesktopAgentServer(
        IAgentEndpoint endpoint,
        Func<JsonRpcRequest, CancellationToken, Task<object?>>? handler,
        DiscoveryFile discovery,
        DiscoveryInstanceDto instance,
        string pipeName,
        string token)
    {
        _endpoint = endpoint;
        _connectionOptions = new StreamAgentServerOptions { Token = token, Handler = handler };
        _discovery = discovery;
        _instance = instance;
        PipeName = pipeName;
        Token = token;
        _acceptLoop = Task.Run(() => AcceptLoopAsync(_stopping.Token));
    }

    /// <summary>Pipe name encoding the current process id.</summary>
    public string PipeName { get; }

    /// <summary>Per-launch token; the discovery file is the only place it is published.</summary>
    public string Token { get; }

    /// <summary>Writes discovery metadata and starts accepting authenticated client sessions.</summary>
    public static DesktopAgentServer Start(
        IAgentEndpoint endpoint,
        DesktopAgentServerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        var pipeName = $"xamlmcp.{Environment.ProcessId}";
        var token = Base64Url.Encode(RandomNumberGenerator.GetBytes(32));

        using var process = Process.GetCurrentProcess();
        var capabilities = endpoint.BuildCapabilities();
        var instance = new DiscoveryInstanceDto(
            SchemaVersion: ProtocolInfo.DiscoverySchemaVersion,
            Pid: Environment.ProcessId,
            ProcessStartedUtc: process.StartTime.ToUniversalTime(),
            PipeName: pipeName,
            Token: token,
            ProcessName: process.ProcessName,
            MainWindowTitle: null,
            StartedUtc: DateTime.UtcNow,
            FrameworkId: capabilities.FrameworkId,
            FrameworkVersion: capabilities.FrameworkVersion);
        var discovery = DiscoveryFile.Write(instance, options?.DiscoveryDirectory);

        return new DesktopAgentServer(
            endpoint,
            options?.Handler,
            discovery,
            instance,
            pipeName,
            token);
    }

    /// <summary>Rewrites discovery metadata with the resolved main-window title.</summary>
    public void RefreshMainWindowTitle(string? title)
    {
        _instance = _instance with { MainWindowTitle = title };
        _discovery.Rewrite(_instance);
    }

    /// <summary>Stops accepting, ends the loop, and deletes the discovery file. Idempotent.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _stopping.Cancel();
        try
        {
            await _acceptLoop.ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Shutdown must still remove the live discovery credential if the loop faulted.
        }
        finally
        {
            _stopping.Dispose();
            _discovery.Dispose();
        }
    }

    private async Task AcceptLoopAsync(CancellationToken stopping)
    {
        // Unix needs a persistent listener to preserve already-connected clients in its
        // backlog. Windows DisconnectNamedPipe discards unread final replies, so keep its
        // close/recreate behavior instead of disconnecting a peer after a fatal response.
        var reuseListener = !OperatingSystem.IsWindows();
        var firstListener = true;
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                var options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
                if (!reuseListener && firstListener)
                {
                    options |= PipeOptions.FirstPipeInstance;
                }

                // A Windows client can retain a completed instance while draining its
                // final reply. Permit those instances without creating or serving more
                // than one active session; claim the pipe name only on initial creation.
                // Buffer control replies on Windows: a zero write quota leaves even a
                // short auth rejection pending until its client reads it, delaying the next client.
                using var pipe = new NamedPipeServerStream(
                    PipeName,
                    PipeDirection.InOut,
                    maxNumberOfServerInstances: reuseListener ? 1 : NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    options,
                    inBufferSize: 0,
                    outBufferSize: reuseListener ? 0 : 16 * 1024);
                firstListener = false;

                do
                {
                    await pipe.WaitForConnectionAsync(stopping).ConfigureAwait(false);
                    try
                    {
                        await StreamAgentServer.RunConnectionAsync(
                            pipe,
                            _endpoint,
                            _connectionOptions,
                            stopping,
                            leaveOpen: reuseListener).ConfigureAwait(false);
                    }
                    finally
                    {
                        if (reuseListener)
                        {
                            pipe.Disconnect();
                        }
                    }
                }
                while (reuseListener && !stopping.IsCancellationRequested);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                // A failed accept can leave a Windows pipe needing a reset (for example,
                // a client connected and closed before acceptance). Recreate after errors;
                // transient creation failures also retry instead of ending the accept loop.
                try
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(100), stopping).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }
}
