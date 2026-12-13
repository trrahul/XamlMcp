using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.Framing;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Tests.Hosting;

public sealed class StreamAgentServerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ending_A_Connection_Should_Respect_Stream_Ownership(bool leaveOpen)
    {
        using var stream = new MemoryStream();
        var endpoint = new FakeEndpoint();
        var options = new StreamAgentServerOptions { Token = "token" };

        if (leaveOpen)
        {
            await StreamAgentServer.RunConnectionAsync(stream, endpoint, options, default, leaveOpen: true);
        }
        else
        {
            await StreamAgentServer.RunConnectionAsync(stream, endpoint, options);
        }

        Assert.Equal(leaveOpen, stream.CanRead);
        Assert.Equal(leaveOpen, stream.CanWrite);
    }

    [Fact]
    public async Task Correct_Token_Should_Authenticate_And_Then_Dispatch()
    {
        await using var pair = await TcpStreamPair.CreateAsync();
        using var stopping = new CancellationTokenSource();
        var endpoint = new FakeEndpoint();
        var running = StreamAgentServer.RunConnectionAsync(
            pair.Server, endpoint, new StreamAgentServerOptions { Token = "right-token" }, stopping.Token);

        var auth = await CallAsync(pair.Client, "authenticate", new { token = "right-token" }, 1);
        Assert.Equal("test-framework", auth.GetProperty("result").GetProperty("capabilities")
            .GetProperty("frameworkId").GetString());
        var result = await CallAsync(pair.Client, "getCapabilities", null, 2);
        Assert.Equal("test-framework", result.GetProperty("result").GetProperty("frameworkId").GetString());
        Assert.Equal(1, endpoint.CallCount);

        stopping.Cancel();
        await running.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Authenticated_Attachment_Should_Start_And_Dispose_The_Endpoint_Scope()
    {
        await using var pair = await TcpStreamPair.CreateAsync();
        using var stopping = new CancellationTokenSource();
        var endpoint = new ScopedEndpoint();
        var running = StreamAgentServer.RunConnectionAsync(
            pair.Server, endpoint, new StreamAgentServerOptions { Token = "token" }, stopping.Token);

        await CallAsync(pair.Client, "authenticate", new { token = "token" }, 1);
        Assert.Equal(1, endpoint.BeginCount);
        Assert.Equal(0, endpoint.DisposeCount);

        stopping.Cancel();
        await running.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(1, endpoint.DisposeCount);
    }

    [Fact]
    public async Task Wrong_Token_Should_Return_Typed_Error_And_Close()
    {
        await using var pair = await TcpStreamPair.CreateAsync();
        var running = StreamAgentServer.RunConnectionAsync(
            pair.Server,
            new FakeEndpoint(),
            new StreamAgentServerOptions { Token = "right-token" },
            CancellationToken.None);

        var response = await CallAsync(pair.Client, "authenticate", new { token = "wrong-token" }, 1);
        Assert.Equal("unauthenticated", response.GetProperty("error").GetProperty("data")
            .GetProperty("code").GetString());
        Assert.Null(await new FrameReader(pair.Client, () => 1024).ReadFrameAsync());
        await running.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task First_Call_Other_Than_Authenticate_Should_Close()
    {
        await using var pair = await TcpStreamPair.CreateAsync();
        var running = StreamAgentServer.RunConnectionAsync(
            pair.Server,
            new FakeEndpoint(),
            new StreamAgentServerOptions { Token = "token" },
            CancellationToken.None);

        var response = await CallAsync(pair.Client, "getCapabilities", null, 1);
        Assert.Equal("unauthenticated", response.GetProperty("error").GetProperty("data")
            .GetProperty("code").GetString());
        Assert.Null(await new FrameReader(pair.Client, () => 1024).ReadFrameAsync());
        await running.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Requests_Should_Run_One_At_A_Time_In_Frame_Order()
    {
        await using var pair = await TcpStreamPair.CreateAsync();
        using var stopping = new CancellationTokenSource();
        var firstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var concurrent = 0;
        var maximum = 0;
        var running = StreamAgentServer.RunConnectionAsync(
            pair.Server,
            new FakeEndpoint(),
            new StreamAgentServerOptions
            {
                Token = "token",
                Handler = async (request, cancellationToken) =>
                {
                    var now = Interlocked.Increment(ref concurrent);
                    maximum = Math.Max(maximum, now);
                    try
                    {
                        if (request.Method == "first")
                        {
                            firstEntered.TrySetResult();
                            await releaseFirst.Task.WaitAsync(cancellationToken);
                        }
                        return request.Method;
                    }
                    finally { Interlocked.Decrement(ref concurrent); }
                },
            },
            stopping.Token);
        await CallAsync(pair.Client, "authenticate", new { token = "token" }, 1);

        await WriteAsync(pair.Client, "first", null, 2);
        await WriteAsync(pair.Client, "second", null, 3);
        await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await Task.Delay(100);
        Assert.Equal(1, maximum);
        releaseFirst.TrySetResult();
        Assert.Equal("first", (await ReadAsync(pair.Client)).GetProperty("result").GetString());
        Assert.Equal("second", (await ReadAsync(pair.Client)).GetProperty("result").GetString());

        stopping.Cancel();
        await running.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Malformed_Frame_Should_Return_Parse_Error_And_Close()
    {
        await using var pair = await TcpStreamPair.CreateAsync();
        var running = StreamAgentServer.RunConnectionAsync(
            pair.Server,
            new FakeEndpoint(),
            new StreamAgentServerOptions { Token = "token" },
            CancellationToken.None);

        await new FrameWriter(pair.Client).WriteFrameAsync(Encoding.UTF8.GetBytes("{"));
        var response = await ReadAsync(pair.Client);
        Assert.Equal(-32700, response.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Null(await new FrameReader(pair.Client, () => 1024).ReadFrameAsync());
        await running.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Oversized_PreAuthentication_Frame_Should_Close_Without_Dispatch()
    {
        await using var pair = await TcpStreamPair.CreateAsync();
        var endpoint = new FakeEndpoint();
        var running = StreamAgentServer.RunConnectionAsync(
            pair.Server,
            endpoint,
            new StreamAgentServerOptions { Token = "token" },
            CancellationToken.None);

        await new FrameWriter(pair.Client).WriteFrameAsync(
            new byte[JsonRpcConnection.PreAuthMaxFrameBytes + 1]);

        try
        {
            Assert.Null(await new FrameReader(pair.Client, () => 1024).ReadFrameAsync());
        }
        catch (IOException)
        {
            // TCP may surface the fatal close as a reset when unread oversized payload remains.
        }
        Assert.Equal(0, endpoint.CallCount);
        await running.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Cancellation_Should_End_An_Idle_Connection()
    {
        await using var pair = await TcpStreamPair.CreateAsync();
        using var stopping = new CancellationTokenSource();
        var running = StreamAgentServer.RunConnectionAsync(
            pair.Server,
            new FakeEndpoint(),
            new StreamAgentServerOptions { Token = "token" },
            stopping.Token);

        stopping.Cancel();

        await running.WaitAsync(TimeSpan.FromSeconds(2));
    }

    private static async Task<JsonElement> CallAsync(
        Stream stream, string method, object? parameters, int id)
    {
        await WriteAsync(stream, method, parameters, id);
        return await ReadAsync(stream);
    }

    private static Task WriteAsync(Stream stream, string method, object? parameters, int id)
        => new FrameWriter(stream).WriteFrameAsync(JsonSerializer.SerializeToUtf8Bytes(
            new { jsonrpc = "2.0", id, method, @params = parameters }, InspectorJson.Options));

    private static async Task<JsonElement> ReadAsync(Stream stream)
    {
        var frame = await new FrameReader(stream, () => 1024 * 1024).ReadFrameAsync();
        return frame is null
            ? throw new EndOfStreamException("The test connection closed before a response.")
            : JsonSerializer.Deserialize<JsonElement>(frame);
    }

    private sealed class FakeEndpoint : IAgentEndpoint
    {
        public int CallCount { get; private set; }

        public CapabilitiesDto BuildCapabilities() => new(
            "Test.Agent", "1", ProtocolInfo.ProtocolVersion, "test-framework", "1",
            new Dictionary<string, bool> { ["tree"] = true });

        public Task<object?> HandleAsync(JsonRpcRequest request, CancellationToken cancellationToken)
        {
            CallCount++;
            return request.Method == "getCapabilities"
                ? Task.FromResult<object?>(BuildCapabilities())
                : throw new InspectorRpcException(
                    InspectorErrorCode.MethodNotFound, $"Unknown method '{request.Method}'.");
        }
    }

    private sealed class ScopedEndpoint : IAgentEndpoint, IAttachmentScopedEndpoint
    {
        public int BeginCount { get; private set; }
        public int DisposeCount { get; private set; }

        public IDisposable BeginAttachment()
        {
            BeginCount++;
            return new Subscription(() => DisposeCount++);
        }

        public CapabilitiesDto BuildCapabilities() => new(
            "Test.Agent", "1", ProtocolInfo.ProtocolVersion, "test-framework", "1",
            new Dictionary<string, bool>());

        public Task<object?> HandleAsync(JsonRpcRequest request, CancellationToken cancellationToken)
            => Task.FromResult<object?>(null);
    }

    private sealed class TcpStreamPair(TcpClient serverClient, TcpClient client) : IAsyncDisposable
    {
        public NetworkStream Server { get; } = serverClient.GetStream();
        public NetworkStream Client { get; } = client.GetStream();

        public static async Task<TcpStreamPair> CreateAsync()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var client = new TcpClient(AddressFamily.InterNetwork);
                var connect = client.ConnectAsync(
                    IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
                var serverClient = await listener.AcceptTcpClientAsync();
                await connect;
                return new TcpStreamPair(serverClient, client);
            }
            finally { listener.Stop(); }
        }

        public async ValueTask DisposeAsync()
        {
            await Client.DisposeAsync();
            await Server.DisposeAsync();
            serverClient.Dispose();
            client.Dispose();
        }
    }
}
