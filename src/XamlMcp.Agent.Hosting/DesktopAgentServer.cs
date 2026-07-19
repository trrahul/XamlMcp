using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Agent.Hosting;

/// <summary>The named-pipe JSON-RPC host, with per-launch token auth and one session at a time.</summary>
public sealed class DesktopAgentServer : IAsyncDisposable
{
    private readonly IAgentEndpoint _endpoint;
    private readonly Func<JsonRpcRequest, CancellationToken, Task<object?>> _handler;
    private readonly DiscoveryFile _discovery;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _acceptLoop;
    private DiscoveryInstanceDto _instance;
    private int _disposed;

    private DesktopAgentServer(
        IAgentEndpoint endpoint,
        Func<JsonRpcRequest, CancellationToken, Task<object?>> handler,
        DiscoveryFile discovery,
        DiscoveryInstanceDto instance,
        string pipeName,
        string token)
    {
        _endpoint = endpoint;
        _handler = handler;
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
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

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
            options?.Handler ?? endpoint.HandleAsync,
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
        while (!stopping.IsCancellationRequested)
        {
            using var pipe = new NamedPipeServerStream(
                PipeName,
                PipeDirection.InOut,
                maxNumberOfServerInstances: 1,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await pipe.WaitForConnectionAsync(stopping).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(100), stopping).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                continue;
            }

            JsonRpcConnection? connection = null;
            connection = new JsonRpcConnection(
                pipe,
                (request, cancellationToken) =>
                    HandleWithAuthAsync(connection!, request, cancellationToken),
                leaveOpen: true);
            await connection.RunAsync(stopping).ConfigureAwait(false);

            try
            {
                pipe.Disconnect();
            }
            catch (InvalidOperationException)
            {
                // Peer already disconnected.
            }
        }
    }

    private Task<object?> HandleWithAuthAsync(
        JsonRpcConnection connection,
        JsonRpcRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Method == JsonRpcConnection.AuthenticateMethod)
        {
            var authentication = request.Params?.Deserialize<AuthenticateRequest>(InspectorJson.Options);
            if (authentication is null || !TokensMatch(authentication.Token))
            {
                throw new InspectorRpcException(InspectorErrorCode.Unauthenticated, "Invalid token.");
            }

            connection.IsAuthenticated = true;
            return Task.FromResult<object?>(new AuthenticateResult(_endpoint.BuildCapabilities()));
        }

        return _handler(request, cancellationToken);
    }

    private bool TokensMatch(string? presented)
        => presented is not null
           && CryptographicOperations.FixedTimeEquals(
               Encoding.UTF8.GetBytes(presented),
               Encoding.UTF8.GetBytes(Token));
}
