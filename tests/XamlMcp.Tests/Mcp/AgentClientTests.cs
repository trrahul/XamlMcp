using System.Diagnostics;
using System.Text;
using System.Text.Json;
using ModelContextProtocol;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Server;
using Xunit;

namespace XamlMcp.Tests.Mcp;

public class AgentClientTests
{
    [Fact]
    public async Task Connecting_With_The_Discovery_Token_Should_Yield_Capabilities()
    {
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Start();

        await using var client = await AgentClient.ConnectAsync(agent.Instance);

        Assert.Equal("XamlMcp.Avalonia", client.Capabilities.Product);
        Assert.True(client.Capabilities.Tools["tree"]);
    }

    [Fact]
    public async Task Connecting_With_A_Wrong_Token_Should_Throw_McpException()
    {
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Start();

        var tampered = agent.Instance with { Token = agent.Instance.Token + "-wrong" };

        var exception = await Assert.ThrowsAsync<McpException>(
            () => AgentClient.ConnectAsync(tampered));
        Assert.Contains("Invalid token.", exception.Message);
    }

    [Fact]
    public async Task Calling_A_Method_Should_Round_Trip_Params_And_Result()
    {
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("echo", p => new { Echoed = p });
        agent.Start();

        await using var client = await AgentClient.ConnectAsync(agent.Instance);

        var result = await client.CallAsync("echo", new { SomeValue = 42 });

        Assert.Equal(42, result.GetProperty("echoed").GetProperty("someValue").GetInt32());

        // Proves the wire actually carried camelCase property names, not just that the round
        // trip worked (InspectorJson.Options.PropertyNamingPolicy is CamelCase).
        var lastParams = agent.LastParams("echo");
        Assert.True(lastParams!.Value.TryGetProperty("someValue", out var value));
        Assert.Equal(42, value.GetInt32());
    }

    [Fact]
    public async Task A_Typed_Agent_Error_Should_Throw_InspectorRpcException_With_Code_And_Message()
    {
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("stale-snapshot", _ =>
            throw new InspectorRpcException(InspectorErrorCode.StaleSnapshot, "Snapshot is stale; re-query."));
        agent.Start();

        await using var client = await AgentClient.ConnectAsync(agent.Instance);

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(
            () => client.CallAsync("stale-snapshot", null));

        Assert.Equal(InspectorErrorCode.StaleSnapshot, exception.Code);
        Assert.Equal("Snapshot is stale; re-query.", exception.Message);
    }

    [Fact]
    public async Task Concurrent_Calls_Should_Serialize_Not_Interleave()
    {
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("slow-echo", p =>
        {
            Thread.Sleep(150);
            return new { Echoed = p };
        });
        agent.Start();

        await using var client = await AgentClient.ConnectAsync(agent.Instance);

        var first = client.CallAsync("slow-echo", new { N = 1 });
        var second = client.CallAsync("slow-echo", new { N = 2 });

        var results = await Task.WhenAll(first, second);

        Assert.Equal(1, results[0].GetProperty("echoed").GetProperty("n").GetInt32());
        Assert.Equal(2, results[1].GetProperty("echoed").GetProperty("n").GetInt32());
    }

    [Fact]
    public async Task A_Dead_Pipe_Should_Throw_AgentDisconnectedException_On_The_Next_Call()
    {
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("ping", _ => new { Ok = true });
        agent.Start();

        await using var client = await AgentClient.ConnectAsync(agent.Instance);
        await client.CallAsync("ping", null);

        await agent.DisposeAsync();

        await Assert.ThrowsAsync<AgentDisconnectedException>(() => client.CallAsync("ping", null));
        Assert.True(client.IsDead);
    }

    [Fact]
    public async Task Connecting_To_An_Absent_Pipe_Should_Fail_Within_The_Deadline()
    {
        var instance = new DiscoveryInstanceDto(
            SchemaVersion: ProtocolInfo.DiscoverySchemaVersion,
            Pid: Environment.ProcessId,
            ProcessStartedUtc: DateTime.UtcNow,
            PipeName: $"xamlmcp-test-absent.{Guid.NewGuid()}",
            Token: "unused",
            ProcessName: "test",
            MainWindowTitle: null,
            StartedUtc: DateTime.UtcNow,
            FrameworkId: "avalonia",
            FrameworkVersion: "11.3.18");

        var stopwatch = Stopwatch.StartNew();
        await Assert.ThrowsAsync<McpException>(() => AgentClient.ConnectAsync(instance));
        stopwatch.Stop();

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(29));
    }

    [Fact]
    public async Task A_Response_Larger_Than_The_Request_Cap_Should_Still_Be_Read()
    {
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        // Above JsonRpcConnection.MaxFrameBytes (1 MiB, the AGENT's request cap - irrelevant to
        // a response the client reads), below AgentClient.MaxResponseFrameBytes (16 MiB).
        var payload = new string('a', 2 * 1024 * 1024);
        agent.Handle("big", _ => new { Data = payload });
        agent.Start();

        await using var client = await AgentClient.ConnectAsync(agent.Instance);

        var result = await client.CallAsync("big", null);

        Assert.Equal(payload.Length, result.GetProperty("data").GetString()!.Length);
    }

    [Fact]
    public async Task Cancelling_While_Queued_Behind_Another_Call_Should_Not_Kill_The_Client()
    {
        var firstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var releaseFirst = new ManualResetEventSlim();
        var pingCalls = 0;
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.HandleCancelable("slow", (_, cancellationToken) =>
        {
            firstEntered.SetResult();
            releaseFirst.Wait(cancellationToken);
            return new { Ok = true };
        });
        agent.Handle("ping", _ =>
        {
            Interlocked.Increment(ref pingCalls);
            return new { Ok = true };
        });
        agent.Start();

        await using var client = await AgentClient.ConnectAsync(agent.Instance);

        var first = client.CallAsync("slow", null);
        try
        {
            await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            using var cts = new CancellationTokenSource();
            var second = client.CallAsync("ping", null, cts.Token);
            Assert.False(second.IsCompleted);
            cts.Cancel();

            var exception = await Assert.ThrowsAsync<OperationCanceledException>(
                () => second.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(cts.Token, exception.CancellationToken);

            // The first request still holds the gate: the cancelled call must not reach the wire.
            Assert.False(first.IsCompleted);
            Assert.Equal(0, Volatile.Read(ref pingCalls));
            Assert.False(client.IsDead);
        }
        finally
        {
            releaseFirst.Set();
        }

        var firstResult = await first.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(firstResult.GetProperty("ok").GetBoolean());

        var third = await client.CallAsync("ping", null);
        Assert.True(third.GetProperty("ok").GetBoolean());
        Assert.Equal(1, Volatile.Read(ref pingCalls));
        Assert.False(client.IsDead);
    }

    [Fact]
    public async Task A_Timed_Out_Call_Should_Mark_The_Client_Dead()
    {
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        // Waits on the connection's own cancellation token instead of Thread.Sleep(Timeout.
        // Infinite) - the client-side timeout below never reaches the server, so this handler
        // would otherwise block a thread pool thread forever; agent.DisposeAsync() (below, via
        // `await using`) cancels that token and reclaims it.
        agent.HandleCancelable("hang", (_, ct) =>
        {
            ct.WaitHandle.WaitOne();
            return null;
        });
        agent.Start();

        await using var client = await AgentClient.ConnectAsync(agent.Instance);
        client.CallTimeout = TimeSpan.FromMilliseconds(200);

        await Assert.ThrowsAsync<AgentTimeoutException>(() => client.CallAsync("hang", null));
        Assert.True(client.IsDead);

        await Assert.ThrowsAsync<AgentDisconnectedException>(() => client.CallAsync("ping", null));
    }

    [Fact]
    public async Task WaitFor_Should_Add_The_Requested_Wait_Budget_To_The_Normal_Call_Deadline()
    {
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle(ProtocolMethods.WaitFor, _ =>
        {
            Thread.Sleep(150);
            return new { Satisfied = true };
        });
        agent.Start();

        await using var client = await AgentClient.ConnectAsync(agent.Instance);
        client.CallTimeout = TimeSpan.FromMilliseconds(75);

        var result = await client.CallAsync(ProtocolMethods.WaitFor, new WaitForRequest
        {
            Target = new TargetDto { Name = "save" },
            Condition = WaitCondition.Exists,
            TimeoutMs = 200,
            PollIntervalMs = 50,
        });

        Assert.True(result.GetProperty("satisfied").GetBoolean());
        Assert.False(client.IsDead);
    }

    [Fact]
    public async Task Disposing_During_An_InFlight_Call_Should_Surface_AgentDisconnectedException()
    {
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("slow", _ =>
        {
            Thread.Sleep(2000);
            return new { Ok = true };
        });
        agent.Start();

        var client = await AgentClient.ConnectAsync(agent.Instance);

        // No token passed - the call is in flight (request already written, awaiting the
        // response) when DisposeAsync races it below.
        var pending = client.CallAsync("slow", null);
        await Task.Delay(100);

        await client.DisposeAsync();

        // The dispose race must surface as AgentDisconnectedException, not the raw
        // ObjectDisposedException from the pipe read or from the gate's own disposal.
        await Assert.ThrowsAsync<AgentDisconnectedException>(() => pending);
    }

    [Fact]
    public async Task Cancelling_MidFlight_Should_Mark_The_Client_Dead()
    {
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("slow", _ =>
        {
            Thread.Sleep(2000);
            return new { Ok = true };
        });
        agent.Handle("ping", _ => new { Ok = true });
        agent.Start();

        await using var client = await AgentClient.ConnectAsync(agent.Instance);

        using var cts = new CancellationTokenSource();
        var pending = client.CallAsync("slow", null, cts.Token);

        // Give the request bytes time to actually go out before cancelling - this must be a
        // mid-flight cancel (I/O already started), not a queued-behind-the-gate one.
        await Task.Delay(100);
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => pending);

        // The stream is unsynchronized now (request written, response never fully read) - the
        // client must be dead immediately, without ever touching the wire for the next call.
        await Assert.ThrowsAsync<AgentDisconnectedException>(() => client.CallAsync("ping", null));
        Assert.True(client.IsDead);
    }

    [Fact]
    public async Task A_Connect_Timeout_Error_Should_Not_Contain_The_Pipe_Name()
    {
        var instance = new DiscoveryInstanceDto(
            SchemaVersion: ProtocolInfo.DiscoverySchemaVersion,
            Pid: Environment.ProcessId,
            ProcessStartedUtc: DateTime.UtcNow,
            PipeName: $"xamlmcp-test-absent.{Guid.NewGuid()}",
            Token: "unused",
            ProcessName: "test",
            MainWindowTitle: null,
            StartedUtc: DateTime.UtcNow,
            FrameworkId: "avalonia",
            FrameworkVersion: "11.3.18");

        var exception = await Assert.ThrowsAsync<McpException>(() => AgentClient.ConnectAsync(instance));

        // Neither secret ever crosses the MCP boundary; the pid is the only identifying detail
        // that is safe to surface.
        Assert.DoesNotContain(instance.PipeName, exception.Message);
        Assert.DoesNotContain(instance.Token, exception.Message);
        Assert.Contains($"pid {instance.Pid}", exception.Message);
    }

    [Fact]
    public async Task A_Malformed_Handshake_Result_Should_Throw_A_Sanitized_McpException()
    {
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.HandleRaw(JsonRpcConnection.AuthenticateMethod, request =>
        {
            var id = request.Id!.Value.GetInt32();
            // "result" is a bare JSON string, not the AuthenticateResult object shape - forces a
            // JsonException on the client's Deserialize<AuthenticateResult> call.
            var json = $"{{\"jsonrpc\":\"2.0\",\"id\":{id},\"result\":\"garbage\"}}";
            return Encoding.UTF8.GetBytes(json);
        });
        agent.Start();

        // ThrowsAsync<McpException> itself proves no raw JsonException escaped: if one had, this
        // assertion would fail with "expected McpException but got JsonException".
        var exception = await Assert.ThrowsAsync<McpException>(
            () => AgentClient.ConnectAsync(agent.Instance));

        Assert.Equal("Agent handshake returned a malformed result.", exception.Message);
    }

    [Fact]
    public async Task A_Null_Capabilities_Handshake_Should_Throw_A_Sanitized_McpException()
    {
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.HandleRaw(JsonRpcConnection.AuthenticateMethod, request =>
        {
            var id = request.Id!.Value.GetInt32();
            var json = $"{{\"jsonrpc\":\"2.0\",\"id\":{id},\"result\":{{\"capabilities\":null}}}}";
            return Encoding.UTF8.GetBytes(json);
        });
        agent.Start();

        var exception = await Assert.ThrowsAsync<McpException>(
            () => AgentClient.ConnectAsync(agent.Instance));

        Assert.Equal("Agent handshake returned a malformed result.", exception.Message);
    }

    [Fact]
    public async Task A_NonString_Error_Message_Should_Be_Treated_As_A_Malformed_Envelope()
    {
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.HandleRaw("bad-error", request =>
        {
            var id = request.Id!.Value.GetInt32();
            var json = $"{{\"jsonrpc\":\"2.0\",\"id\":{id},\"error\":{{\"code\":1000,\"message\":123}}}}";
            return Encoding.UTF8.GetBytes(json);
        });
        agent.Start();

        await using var client = await AgentClient.ConnectAsync(agent.Instance);

        await Assert.ThrowsAsync<AgentDisconnectedException>(() => client.CallAsync("bad-error", null));
        Assert.True(client.IsDead);
    }
}
