using System.IO.Pipes;
using System.Reflection;
using System.Text.Json;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.Framing;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Tests.Mcp;
using Xunit;

namespace XamlMcp.Tests.Hosting;

public class InspectorServerTests : IDisposable
{
    private readonly TempDiscoveryDirectory _discovery = new();

    public void Dispose() => _discovery.Dispose();

    private DesktopAgentServer StartServer(DesktopAgentServerOptions? options = null)
        => DesktopAgentServer.Start(
            new FakeEndpoint(),
            options ?? new DesktopAgentServerOptions { DiscoveryDirectory = _discovery.Path });

    private static async Task<NamedPipeClientStream> ConnectAsync(string pipeName)
    {
        var client = new NamedPipeClientStream(
            ".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5000);
        return client;
    }

    private static async Task<JsonElement?> CallAsync(
        Stream stream, string method, object? @params, int id, CancellationToken cancellationToken = default)
    {
        var request = new { jsonrpc = "2.0", id, method, @params };
        await new FrameWriter(stream).WriteFrameAsync(
            JsonSerializer.SerializeToUtf8Bytes(request, InspectorJson.Options), cancellationToken);
        var frame = await new FrameReader(stream, () => 1024 * 1024).ReadFrameAsync(cancellationToken);
        return frame is null ? null : JsonSerializer.Deserialize<JsonElement>(frame);
    }

    [Fact]
    public async Task Authenticating_With_The_Right_Token_Should_Return_Capabilities_Then_Serve()
    {
        await using var server = StartServer();
        using var client = await ConnectAsync(server.PipeName);

        var auth = await CallAsync(client, "authenticate", new { token = server.Token }, 1);
        Assert.Equal(
            "Test.Agent",
            auth!.Value.GetProperty("result").GetProperty("capabilities").GetProperty("product").GetString());

        var capabilities = await CallAsync(client, "getCapabilities", null, 2);
        Assert.True(capabilities!.Value.GetProperty("result").GetProperty("tools").GetProperty("tree").GetBoolean());
    }

    [Fact]
    public async Task Authenticating_With_A_Wrong_Token_Should_Error_And_Close()
    {
        await using var server = StartServer();
        using var client = await ConnectAsync(server.PipeName);

        var response = await CallAsync(client, "authenticate", new { token = "nope" }, 1);
        Assert.Equal(
            (int)InspectorErrorCode.Unauthenticated,
            response!.Value.GetProperty("error").GetProperty("code").GetInt32());

        var afterClose = await new FrameReader(client, () => 1024).ReadFrameAsync();
        Assert.Null(afterClose);
    }

    [Fact]
    public async Task A_Rejected_Client_Should_Keep_Its_Error_After_The_Next_Client_Is_Served()
    {
        await using var server = StartServer();
        using var rejected = await ConnectAsync(server.PipeName);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await new FrameWriter(rejected).WriteFrameAsync(JsonSerializer.SerializeToUtf8Bytes(
            new { jsonrpc = "2.0", id = 1, method = "authenticate", @params = new { token = "wrong" } },
            InspectorJson.Options), timeout.Token);

        // Delay reading until another session is served, proving the failed session has
        // finished teardown. DisconnectNamedPipe would discard the buffered error reply.
        using var replacement = new NamedPipeClientStream(
            ".", server.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        try
        {
            await replacement.ConnectAsync(5000, timeout.Token);
        }
        catch (TimeoutException ex)
        {
            // Report a stalled session separately from an unobserved background-loop fault.
            var acceptLoop = typeof(DesktopAgentServer)
                .GetField("_acceptLoop", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.GetValue(server) as Task;
            throw new TimeoutException(
                $"Replacement connection timed out while the rejected client delayed its read. " +
                $"Accept loop: {acceptLoop?.Status}; fault: {acceptLoop?.Exception}", ex);
        }
        var auth = await CallAsync(replacement, "authenticate", new { token = server.Token }, 1, timeout.Token);
        Assert.True(auth!.Value.TryGetProperty("result", out _));
        var capabilities = await CallAsync(replacement, "getCapabilities", null, 2, timeout.Token);
        Assert.True(capabilities!.Value.TryGetProperty("result", out _));

        var frame = await new FrameReader(rejected, () => 1024).ReadFrameAsync(timeout.Token);
        Assert.NotNull(frame);
        var response = JsonSerializer.Deserialize<JsonElement>(frame);
        Assert.Equal((int)InspectorErrorCode.Unauthenticated,
            response.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Null(await new FrameReader(rejected, () => 1024).ReadFrameAsync(timeout.Token));
    }

    [Fact]
    public async Task An_Abrupt_PreAuthentication_Disconnect_Should_Not_Block_The_Next_Client()
    {
        await using var server = StartServer();
        using (var abandoned = await ConnectAsync(server.PipeName))
        {
            // Close before sending any frame; on Windows this can race the accept call.
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var replacement = await ConnectAsync(server.PipeName);
        var auth = await CallAsync(replacement, "authenticate", new { token = server.Token }, 1, timeout.Token);
        Assert.True(auth!.Value.TryGetProperty("result", out _));
        var capabilities = await CallAsync(replacement, "getCapabilities", null, 2, timeout.Token);
        Assert.True(capabilities!.Value.TryGetProperty("result", out _));
    }

    [Fact]
    public async Task Starting_Should_Write_The_Discovery_File_And_Dispose_Should_Delete_It()
    {
        string path;
        await using (var server = StartServer())
        {
            path = Path.Combine(_discovery.Path, $"{Environment.ProcessId}.json");
            Assert.True(File.Exists(path));

            // Read through the version-guarded path (amendment A1) - proves the written file
            // carries the current SchemaVersion, not just that the DTO round-trips.
            var instance = DiscoveryReader.TryRead(await File.ReadAllTextAsync(path))
                ?? throw new InvalidOperationException("discovery file failed the schema-version probe");
            Assert.Equal(ProtocolInfo.DiscoverySchemaVersion, instance.SchemaVersion);
            Assert.Equal(Environment.ProcessId, instance.Pid);
            Assert.Equal(server.PipeName, instance.PipeName);
            Assert.Equal(server.Token, instance.Token);
            Assert.NotEmpty(instance.ProcessName);
            Assert.Equal("test-framework", instance.FrameworkId);
            Assert.Equal("1.2.3", instance.FrameworkVersion);
        }

        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task Disposing_Twice_Should_Not_Throw()
    {
        var server = StartServer();

        await server.DisposeAsync();
        await server.DisposeAsync();
    }

    [Fact]
    public async Task RefreshMainWindowTitle_Should_Rewrite_The_Discovery_File()
    {
        await using var server = StartServer();
        var path = Path.Combine(_discovery.Path, $"{Environment.ProcessId}.json");

        server.RefreshMainWindowTitle("TestHost Main");

        var instance = JsonSerializer.Deserialize<DiscoveryInstanceDto>(
            await File.ReadAllTextAsync(path), InspectorJson.Options)!;
        Assert.Equal("TestHost Main", instance.MainWindowTitle);
    }

    [Fact]
    public async Task Calling_RefreshMainWindowTitle_After_Dispose_Should_Not_Recreate_The_Discovery_File()
    {
        var server = StartServer();
        var path = Path.Combine(_discovery.Path, $"{Environment.ProcessId}.json");
        await server.DisposeAsync();
        Assert.False(File.Exists(path));

        // The lazy title refresh is posted at Background priority and can fire after (or
        // race) disposal - it must not resurrect the discovery file of a dead server.
        server.RefreshMainWindowTitle("late title");

        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task A_Second_Client_Should_Not_Be_Served_Until_The_First_Session_Ends()
    {
        await using var server = StartServer();
        using var first = await ConnectAsync(server.PipeName);
        await CallAsync(first, "authenticate", new { token = server.Token }, 1);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var second = new NamedPipeClientStream(
            ".", server.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        var connecting = second.ConnectAsync(timeout.Token);
        var authenticating = AuthenticateSecondAsync();

        if (!OperatingSystem.IsWindows())
        {
            // Unix clients connect into the listener backlog before they are served. Ensure
            // the pending connection exists before ending the first session: disposing the
            // listener between sessions would drop this client instead of accepting it next.
            await connecting;
        }

        var winner = await Task.WhenAny(authenticating, Task.Delay(100, timeout.Token));
        Assert.NotSame(authenticating, winner);
        var capabilities = await CallAsync(first, "getCapabilities", null, 2, timeout.Token);
        Assert.True(capabilities!.Value.TryGetProperty("result", out _));

        first.Dispose();

        var auth = await authenticating;
        Assert.True(auth!.Value.TryGetProperty("result", out _));
        var secondCapabilities = await CallAsync(second, "getCapabilities", null, 2, timeout.Token);
        Assert.True(secondCapabilities!.Value.TryGetProperty("result", out _));

        async Task<JsonElement?> AuthenticateSecondAsync()
        {
            await connecting;
            return await CallAsync(second, "authenticate", new { token = server.Token }, 1, timeout.Token);
        }
    }

    [Fact]
    public async Task Each_Replacement_Session_Should_Require_Its_Own_Valid_Token()
    {
        await using var server = StartServer();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using (var first = await ConnectAsync(server.PipeName))
        {
            var auth = await CallAsync(first, "authenticate", new { token = server.Token }, 1, timeout.Token);
            Assert.True(auth!.Value.TryGetProperty("result", out _));
        }

        using (var unauthenticated = await ConnectAsync(server.PipeName))
        {
            var response = await CallAsync(unauthenticated, "getCapabilities", null, 1, timeout.Token);
            Assert.Equal((int)InspectorErrorCode.Unauthenticated,
                response!.Value.GetProperty("error").GetProperty("code").GetInt32());
            Assert.Null(await new FrameReader(unauthenticated, () => 1024).ReadFrameAsync(timeout.Token));
        }

        using (var rejected = await ConnectAsync(server.PipeName))
        {
            var response = await CallAsync(rejected, "authenticate", new { token = "wrong" }, 1, timeout.Token);
            Assert.Equal((int)InspectorErrorCode.Unauthenticated,
                response!.Value.GetProperty("error").GetProperty("code").GetInt32());
            Assert.Null(await new FrameReader(rejected, () => 1024).ReadFrameAsync(timeout.Token));
        }

        using var replacement = await ConnectAsync(server.PipeName);
        var replacementAuth = await CallAsync(
            replacement, "authenticate", new { token = server.Token }, 1, timeout.Token);
        Assert.True(replacementAuth!.Value.TryGetProperty("result", out _));
        var capabilities = await CallAsync(replacement, "getCapabilities", null, 2, timeout.Token);
        Assert.True(capabilities!.Value.TryGetProperty("result", out _));
    }

    [Fact]
    public async Task Disposing_Server_Should_End_An_Authenticated_Idle_Session()
    {
        await using var server = StartServer();
        using var client = await ConnectAsync(server.PipeName);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await CallAsync(client, "authenticate", new { token = server.Token }, 1, timeout.Token);
        var reading = new FrameReader(client, () => 1024).ReadFrameAsync(timeout.Token);

        await server.DisposeAsync().AsTask().WaitAsync(timeout.Token);

        Assert.Null(await reading);
    }

    [Fact]
    public async Task The_First_Call_Must_Be_Authenticate()
    {
        await using var server = StartServer();
        using var client = await ConnectAsync(server.PipeName);

        var response = await CallAsync(client, "getCapabilities", null, 1);

        Assert.Equal(
            (int)InspectorErrorCode.Unauthenticated,
            response!.Value.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Null(await new FrameReader(client, () => 1024).ReadFrameAsync());
    }

    [Fact]
    public async Task A_Post_Authentication_Handler_Override_Should_Win()
    {
        var options = new DesktopAgentServerOptions
        {
            DiscoveryDirectory = _discovery.Path,
            Handler = (request, _) => Task.FromResult<object?>(new { source = request.Method }),
        };
        await using var server = StartServer(options);
        using var client = await ConnectAsync(server.PipeName);
        await CallAsync(client, "authenticate", new { token = server.Token }, 1);

        var response = await CallAsync(client, "custom", null, 2);

        Assert.Equal("custom", response!.Value.GetProperty("result").GetProperty("source").GetString());
    }

    [Fact]
    public void Hosting_Assembly_Should_Reference_Protocol_But_No_UI_Framework()
    {
        var references = typeof(DesktopAgentServer).Assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .ToArray();

        Assert.Contains("XamlMcp.Protocol", references);
        Assert.DoesNotContain(references, name => name.StartsWith("Avalonia", StringComparison.Ordinal));
        Assert.DoesNotContain(references, name => name.StartsWith("Presentation", StringComparison.Ordinal));
    }

    private sealed class FakeEndpoint : IAgentEndpoint
    {
        private static readonly CapabilitiesDto Capabilities = new(
            Product: "Test.Agent",
            ProductVersion: "4.5.6",
            ProtocolVersion: ProtocolInfo.ProtocolVersion,
            FrameworkId: "test-framework",
            FrameworkVersion: "1.2.3",
            Tools: new Dictionary<string, bool> { ["tree"] = true });

        public CapabilitiesDto BuildCapabilities() => Capabilities;

        public Task<object?> HandleAsync(JsonRpcRequest request, CancellationToken cancellationToken)
            => request.Method == "getCapabilities"
                ? Task.FromResult<object?>(Capabilities)
                : throw new InspectorRpcException(
                    InspectorErrorCode.MethodNotFound,
                    $"Unknown method '{request.Method}'.");
    }
}
