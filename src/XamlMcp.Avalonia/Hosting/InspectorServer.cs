using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Hosting;

/// <summary>Host options; defaults serve production, overrides serve tests.</summary>
public sealed record InspectorServerOptions
{
    /// <summary>Discovery directory override (default: see <see cref="DiscoveryFile.ResolveDirectory"/>).</summary>
    public string? DiscoveryDirectory { get; init; }

    /// <summary>Post-auth request handler override; defaults to the service's method table.</summary>
    public Func<JsonRpcRequest, CancellationToken, Task<object?>>? Handler { get; init; }
}

/// <summary>
/// The named-pipe JSON-RPC host (design §4/§9): pipe name <c>xamlmcp.&lt;pid&gt;</c>,
/// per-launch random token, mandatory authenticate-first handshake, one authenticated session at
/// a time (a single pipe instance — later clients wait at the OS until the current session
/// ends), discovery-file lifecycle tied to the server's lifetime.
/// </summary>
public sealed class InspectorServer : IAsyncDisposable
{
    private readonly InspectorService _service;
    private readonly Func<JsonRpcRequest, CancellationToken, Task<object?>> _handler;
    private readonly DiscoveryFile _discovery;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _acceptLoop;
    private DiscoveryInstanceDto _instance;
    private int _disposed;

    private InspectorServer(
        InspectorService service,
        Func<JsonRpcRequest, CancellationToken, Task<object?>> handler,
        DiscoveryFile discovery,
        DiscoveryInstanceDto instance,
        string pipeName,
        string token)
    {
        _service = service;
        _handler = handler;
        _discovery = discovery;
        _instance = instance;
        PipeName = pipeName;
        Token = token;
        _acceptLoop = Task.Run(() => AcceptLoopAsync(_stopping.Token));
    }

    /// <summary>Pipe name encoding the pid (design §4).</summary>
    public string PipeName { get; }

    /// <summary>Per-launch token; the discovery file is the only place it is published.</summary>
    public string Token { get; }

    /// <summary>Generates the token, writes the discovery file, and starts accepting clients.</summary>
    public static InspectorServer Start(InspectorService service, InspectorServerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(service);
        var pipeName = $"xamlmcp.{Environment.ProcessId}";
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

        using var process = Process.GetCurrentProcess();
        var capabilities = service.BuildCapabilities();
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

        return new InspectorServer(
            service, options?.Handler ?? service.HandleAsync, discovery, instance, pipeName, token);
    }

    /// <summary>
    /// Rewrites the discovery file with the resolved main-window title (design §4: the field is
    /// lazy because attach runs in AfterSetup, before the classic desktop lifetime has created
    /// its MainWindow; M8's list-apps RPC is the consumer).
    /// </summary>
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
            // The accept loop's own fault (anything besides the expected cancellation) must
            // never skip cleanup below - the discovery file is a live credential and must not
            // outlive disposal.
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
            // One instance = the design's "small pending backlog": while this session is
            // served, later clients block inside Connect at the OS until we come back around.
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
                // A persistent failure (e.g. the pipe name is unusable) must not spin the loop
                // hot; back off briefly before retrying.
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
                (request, cancellationToken) => HandleWithAuthAsync(connection!, request, cancellationToken),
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
        JsonRpcConnection connection, JsonRpcRequest request, CancellationToken cancellationToken)
    {
        if (request.Method == JsonRpcConnection.AuthenticateMethod)
        {
            var authentication = request.Params?.Deserialize<AuthenticateRequest>(InspectorJson.Options);
            if (authentication is null || !TokensMatch(authentication.Token))
            {
                // The connection closes any pre-auth frame that did not authenticate (§9).
                throw new InspectorRpcException(InspectorErrorCode.Unauthenticated, "Invalid token.");
            }

            connection.IsAuthenticated = true;
            return Task.FromResult<object?>(new AuthenticateResult(_service.BuildCapabilities()));
        }

        return _handler(request, cancellationToken);
    }

    private bool TokensMatch(string? presented)
        => presented is not null
           && CryptographicOperations.FixedTimeEquals(
               Encoding.UTF8.GetBytes(presented), Encoding.UTF8.GetBytes(Token));
}
