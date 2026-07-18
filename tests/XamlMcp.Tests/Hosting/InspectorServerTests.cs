using System.IO.Pipes;
using System.Text.Json;
using XamlMcp.Avalonia;
using XamlMcp.Avalonia.Compat;
using XamlMcp.Avalonia.Dispatch;
using XamlMcp.Avalonia.Hosting;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;
using XamlMcp.Protocol.Framing;
using XamlMcp.Tests.Nodes;
using Xunit;

namespace XamlMcp.Tests.Hosting;

public class InspectorServerTests : IDisposable
{
    private readonly string _discoveryDir =
        Path.Combine(Path.GetTempPath(), "aai-tests", Path.GetRandomFileName());

    public void Dispose()
    {
        try
        {
            Directory.Delete(_discoveryDir, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }

    private InspectorServer StartServer()
        => InspectorServer.Start(
            new InspectorService(
                AvaloniaCompat.Create(),
                new NodeRegistry(),
                new ListRootsProvider(),
                new PopupRegistry(),
                new UiDispatcher()),
            new InspectorServerOptions { DiscoveryDirectory = _discoveryDir });

    private static async Task<NamedPipeClientStream> ConnectAsync(string pipeName)
    {
        var client = new NamedPipeClientStream(
            ".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5000);
        return client;
    }

    private static async Task<JsonElement?> CallAsync(Stream stream, string method, object? @params, int id)
    {
        var request = new { jsonrpc = "2.0", id, method, @params };
        await new FrameWriter(stream).WriteFrameAsync(
            JsonSerializer.SerializeToUtf8Bytes(request, InspectorJson.Options));
        var frame = await new FrameReader(stream, () => 1024 * 1024).ReadFrameAsync();
        return frame is null ? null : JsonSerializer.Deserialize<JsonElement>(frame);
    }

    [Fact]
    public async Task Authenticating_With_The_Right_Token_Should_Return_Capabilities_Then_Serve()
    {
        await using var server = StartServer();
        using var client = await ConnectAsync(server.PipeName);

        var auth = await CallAsync(client, "authenticate", new { token = server.Token }, 1);
        Assert.Equal(
            "XamlMcp.Avalonia",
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
    public async Task Starting_Should_Write_The_Discovery_File_And_Dispose_Should_Delete_It()
    {
        string path;
        await using (var server = StartServer())
        {
            path = Path.Combine(_discoveryDir, $"{Environment.ProcessId}.json");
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
            Assert.Equal("avalonia", instance.FrameworkId);
            Assert.NotEmpty(instance.FrameworkVersion);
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
        var path = Path.Combine(_discoveryDir, $"{Environment.ProcessId}.json");

        server.RefreshMainWindowTitle("TestHost Main");

        var instance = JsonSerializer.Deserialize<DiscoveryInstanceDto>(
            await File.ReadAllTextAsync(path), InspectorJson.Options)!;
        Assert.Equal("TestHost Main", instance.MainWindowTitle);
    }

    [Fact]
    public async Task Calling_RefreshMainWindowTitle_After_Dispose_Should_Not_Recreate_The_Discovery_File()
    {
        var server = StartServer();
        var path = Path.Combine(_discoveryDir, $"{Environment.ProcessId}.json");
        await server.DisposeAsync();
        Assert.False(File.Exists(path));

        // The lazy title refresh is posted at Background priority and can fire after (or
        // race) disposal - it must not resurrect the discovery file of a dead server.
        server.RefreshMainWindowTitle("late title");

        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task A_Second_Client_Should_Wait_Until_The_First_Session_Ends()
    {
        await using var server = StartServer();
        var first = await ConnectAsync(server.PipeName);
        await CallAsync(first, "authenticate", new { token = server.Token }, 1);

        var secondConnect = new NamedPipeClientStream(
            ".", server.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        var connecting = secondConnect.ConnectAsync(10_000);

        // While the first session is live, the second client must not be served.
        var winner = await Task.WhenAny(connecting, Task.Delay(500));
        Assert.NotEqual(connecting, winner);

        first.Dispose();
        await connecting;

        var auth = await CallAsync(secondConnect, "authenticate", new { token = server.Token }, 1);
        Assert.True(auth!.Value.TryGetProperty("result", out _));
        secondConnect.Dispose();
    }
}
