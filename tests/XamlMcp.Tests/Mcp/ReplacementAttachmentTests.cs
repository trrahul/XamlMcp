using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol;
using XamlMcp.Protocol;
using XamlMcp.Server;
using XamlMcp.Server.Catalog;
using XamlMcp.Server.Transport;
using Xunit;

namespace XamlMcp.Tests.Mcp;

public sealed class ReplacementAttachmentTests
{
    [Fact]
    public async Task Replacement_Should_Ignore_Baseline_And_Publish_One_Ready_New_Instance()
    {
        await using var oldAgent = ReadyAgent();
        await using var newAgent = ReadyAgent();
        oldAgent.Start();
        newAgent.Start();
        var oldItem = Item("old", oldAgent);
        var newItem = Item("new", newAgent) with
        {
            MainWindowTitle = "Changed title",
            FrameworkVersion = "12.0",
        };
        var source = new ScriptedSource([oldItem], [oldItem, newItem]);
        await using var session = new AgentSession(new CompositeAgentCatalog([source]));
        await session.AttachAsync(oldItem.InstanceId);
        var oldClient = session.Current;

        var result = await session.AttachAsync(
            new AttachRequest(null, null, true, 1_000));

        Assert.Equal(newItem.InstanceId, result.Attachment?.InstanceId);
        Assert.True(result.Attachment?.Replacement);
        Assert.NotSame(oldClient, session.Current);
        Assert.True(oldClient!.IsDead);
        Assert.Equal(TimeSpan.FromSeconds(30), session.Current!.CallTimeout);
        var probe = newAgent.LastParams(ProtocolMethods.GetTree)!.Value;
        Assert.Equal("visual", probe.GetProperty("scope").GetString());
        Assert.Equal(0, probe.GetProperty("depth").GetInt32());
        Assert.Equal(1, probe.GetProperty("maxNodes").GetInt32());
    }

    [Fact]
    public async Task More_Than_One_New_Match_Should_Return_Bounded_Typed_Ambiguity()
    {
        await using var oldAgent = ReadyAgent();
        oldAgent.Start();
        var oldItem = Item("old", oldAgent);
        var candidates = Enumerable.Range(1, 7)
            .Select(index => oldItem with { InstanceId = $"new-{index}" })
            .ToArray();
        var source = new ScriptedSource([oldItem], [oldItem, .. candidates]);
        await using var session = new AgentSession(new CompositeAgentCatalog([source]));
        await session.AttachAsync(oldItem.InstanceId);

        var exception = await Assert.ThrowsAsync<McpException>(() => session.AttachAsync(
            new AttachRequest(null, null, true, 1_000)));

        using var error = JsonDocument.Parse(exception.Message);
        Assert.Equal("replacement-ambiguous", error.RootElement.GetProperty("code").GetString());
        var details = error.RootElement.GetProperty("details");
        Assert.Equal("attach-candidate-directly", details.GetProperty("recommendedAction").GetString());
        Assert.Equal(5, details.GetProperty("candidates").GetArrayLength());
        Assert.DoesNotContain(oldAgent.Instance.Token, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(oldAgent.Instance.PipeName, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Internal_Deadline_Should_Return_Typed_Timeout()
    {
        await using var oldAgent = ReadyAgent();
        oldAgent.Start();
        var oldItem = Item("old", oldAgent);
        var source = new ScriptedSource([oldItem], [oldItem]);
        await using var session = new AgentSession(new CompositeAgentCatalog([source]));
        await session.AttachAsync(oldItem.InstanceId);

        var exception = await Assert.ThrowsAsync<McpException>(() => session.AttachAsync(
            new AttachRequest(null, null, true, 1_000)));

        using var error = JsonDocument.Parse(exception.Message);
        Assert.Equal("replacement-timeout", error.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "inspect-candidates-then-retry",
            error.RootElement.GetProperty("details").GetProperty("recommendedAction").GetString());
        var replacementScans = source.CallTimestamps.Skip(1).ToArray();
        Assert.True(replacementScans.Length >= 2);
        Assert.All(
            replacementScans.Zip(replacementScans.Skip(1)),
            pair => Assert.True(
                Stopwatch.GetElapsedTime(pair.First, pair.Second) >= TimeSpan.FromMilliseconds(450),
                $"Catalog scans were only {Stopwatch.GetElapsedTime(pair.First, pair.Second)} apart."));
    }

    [Fact]
    public async Task Malformed_Readiness_Should_Remain_Unresponsive_When_A_Later_Scan_Is_Ambiguous()
    {
        await using var oldAgent = ReadyAgent();
        await using var malformedAgent = new FakeAgent(McpTestSupport.SampleCapabilities());
        oldAgent.Start();
        malformedAgent.Handle(ProtocolMethods.GetTree, _ => new { unexpected = true });
        malformedAgent.Start();
        var oldItem = Item("old", oldAgent);
        var malformed = Item("malformed", malformedAgent);
        var second = malformed with { InstanceId = "second" };
        var source = new ScriptedSource(
            [oldItem],
            [oldItem, malformed],
            [oldItem, malformed, second]);
        await using var session = new AgentSession(new CompositeAgentCatalog([source]));
        await session.AttachAsync(oldItem.InstanceId);

        var exception = await Assert.ThrowsAsync<McpException>(() => session.AttachAsync(
            new AttachRequest(null, null, true, 1_000)));

        using var error = JsonDocument.Parse(exception.Message);
        Assert.Equal("replacement-ambiguous", error.RootElement.GetProperty("code").GetString());
        var candidate = error.RootElement.GetProperty("details").GetProperty("candidates")
            .EnumerateArray()
            .Single(value => value.GetProperty("instanceId").GetString() == malformed.InstanceId);
        Assert.Equal("unresponsive", candidate.GetProperty("state").GetString());
        Assert.NotNull(session.Current);
    }

    [Fact]
    public async Task Authentication_Failure_State_Should_Not_Regress_On_A_Later_Scan()
    {
        await using var oldAgent = ReadyAgent();
        await using var candidateAgent = ReadyAgent();
        oldAgent.Start();
        candidateAgent.Start();
        var oldItem = Item("old", oldAgent);
        var failed = Item("z-failed-auth", candidateAgent) with { Token = "wrong-token" };
        var discovered = Enumerable.Range(1, 6)
            .Select(index => failed with { InstanceId = $"new-{index}" })
            .ToArray();
        var source = new ScriptedSource(
            [oldItem],
            [oldItem, failed],
            [oldItem, failed, .. discovered]);
        await using var session = new AgentSession(new CompositeAgentCatalog([source]));
        await session.AttachAsync(oldItem.InstanceId);

        var exception = await Assert.ThrowsAsync<McpException>(() => session.AttachAsync(
            new AttachRequest(null, null, true, 1_000)));

        using var error = JsonDocument.Parse(exception.Message);
        Assert.Equal("replacement-ambiguous", error.RootElement.GetProperty("code").GetString());
        var candidate = error.RootElement.GetProperty("details").GetProperty("candidates")
            .EnumerateArray()
            .Single(value => value.GetProperty("instanceId").GetString() == failed.InstanceId);
        Assert.Equal("authentication-failed", candidate.GetProperty("state").GetString());
    }

    [Fact]
    public async Task Connection_Failure_Should_Not_Be_Reported_As_Authentication_Failure()
    {
        await using var oldAgent = ReadyAgent();
        oldAgent.Start();
        var oldItem = Item("old", oldAgent);
        var failed = oldItem with
        {
            InstanceId = "failed-connect",
            Connector = new ThrowingConnector(),
        };
        var second = failed with { InstanceId = "second" };
        var source = new ScriptedSource(
            [oldItem],
            [oldItem, failed],
            [oldItem, failed, second]);
        await using var session = new AgentSession(new CompositeAgentCatalog([source]));
        await session.AttachAsync(oldItem.InstanceId);

        var exception = await Assert.ThrowsAsync<McpException>(() => session.AttachAsync(
            new AttachRequest(null, null, true, 1_000)));

        using var error = JsonDocument.Parse(exception.Message);
        var candidate = error.RootElement.GetProperty("details").GetProperty("candidates")
            .EnumerateArray()
            .Single(value => value.GetProperty("instanceId").GetString() == failed.InstanceId);
        Assert.Equal("connection-failed", candidate.GetProperty("state").GetString());
    }

    [Fact]
    public async Task Probe_Interrupted_By_Deadline_Should_Report_Unresponsive()
    {
        await using var oldAgent = ReadyAgent();
        await using var blockedAgent = new FakeAgent(McpTestSupport.SampleCapabilities());
        oldAgent.Start();
        blockedAgent.HandleCancelable(
            ProtocolMethods.GetTree,
            (_, cancellationToken) =>
            {
                cancellationToken.WaitHandle.WaitOne();
                cancellationToken.ThrowIfCancellationRequested();
                return null;
            });
        blockedAgent.Start();
        var oldItem = Item("old", oldAgent);
        var blocked = Item("blocked", blockedAgent);
        var source = new ScriptedSource([oldItem], [oldItem, blocked]);
        await using var session = new AgentSession(new CompositeAgentCatalog([source]));
        await session.AttachAsync(oldItem.InstanceId);

        var exception = await Assert.ThrowsAsync<McpException>(() => session.AttachAsync(
            new AttachRequest(null, null, true, 1_000)));

        using var error = JsonDocument.Parse(exception.Message);
        var candidate = error.RootElement.GetProperty("details").GetProperty("candidates")
            .EnumerateArray()
            .Single(value => value.GetProperty("instanceId").GetString() == blocked.InstanceId);
        Assert.Equal("unresponsive", candidate.GetProperty("state").GetString());
    }

    [Fact]
    public async Task Explicit_Detach_Should_Supersede_A_Wait_Without_Holding_The_Session_Gate()
    {
        await using var oldAgent = ReadyAgent();
        await using var newAgent = ReadyAgent();
        oldAgent.Start();
        newAgent.Start();
        var oldItem = Item("old", oldAgent);
        var newItem = Item("new", newAgent);
        var source = new BlockingSecondScanSource([oldItem], [oldItem, newItem]);
        await using var session = new AgentSession(new CompositeAgentCatalog([source]));
        await session.AttachAsync(oldItem.InstanceId);
        var wait = session.AttachAsync(new AttachRequest(null, null, true, 1_000));
        await source.SecondScanStarted.Task.WaitAsync(TimeSpan.FromSeconds(1));

        await session.DetachAsync();
        source.ReleaseSecondScan.TrySetResult();
        var exception = await Assert.ThrowsAsync<McpException>(() => wait);

        using var error = JsonDocument.Parse(exception.Message);
        Assert.Equal("attachment-changed", error.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "use-current-attachment-or-retry",
            error.RootElement.GetProperty("details").GetProperty("recommendedAction").GetString());
        Assert.Null(session.Current);
    }

    [Fact]
    public async Task Automatic_Disconnect_Should_Preserve_The_Active_Wait()
    {
        await using var oldAgent = ReadyAgent();
        await using var newAgent = ReadyAgent(logicalTree: true);
        oldAgent.Start();
        newAgent.Start();
        var oldItem = Item("old", oldAgent);
        var newItem = Item("new", newAgent);
        var source = new BlockingSecondScanSource([oldItem], [oldItem, newItem]);
        await using var session = new AgentSession(new CompositeAgentCatalog([source]));
        await session.AttachAsync(oldItem.InstanceId);
        var oldClient = session.Current!;
        var wait = session.AttachAsync(new AttachRequest(null, null, true, 1_000));
        await source.SecondScanStarted.Task.WaitAsync(TimeSpan.FromSeconds(1));

        await session.DetachIfCurrentAsync(oldClient);
        source.ReleaseSecondScan.TrySetResult();
        var result = await wait;

        Assert.Equal(newItem.InstanceId, result.Attachment?.InstanceId);
        Assert.True(result.Attachment?.Replacement);
        Assert.Equal(
            "logical",
            newAgent.LastParams(ProtocolMethods.GetTree)!.Value.GetProperty("scope").GetString());
    }

    [Fact]
    public async Task Concurrent_Direct_Attach_Should_Win_Over_An_Older_Wait()
    {
        await using var oldAgent = ReadyAgent();
        await using var replacementAgent = ReadyAgent();
        await using var directAgent = ReadyAgent();
        oldAgent.Start();
        replacementAgent.Start();
        directAgent.Start();
        var oldItem = Item("old", oldAgent);
        var replacementItem = Item("replacement", replacementAgent);
        var directItem = Item("direct", directAgent) with { ProcessName = "OtherApp" };
        var source = new BlockingSecondScanSource(
            [oldItem],
            [oldItem, replacementItem],
            [directItem]);
        await using var session = new AgentSession(new CompositeAgentCatalog([source]));
        await session.AttachAsync(oldItem.InstanceId);
        var wait = session.AttachAsync(new AttachRequest(null, null, true, 1_000));
        await source.SecondScanStarted.Task.WaitAsync(TimeSpan.FromSeconds(1));

        var direct = await session.AttachAsync(directItem.InstanceId);
        var directClient = session.Current;
        source.ReleaseSecondScan.TrySetResult();
        var exception = await Assert.ThrowsAsync<McpException>(() => wait);

        Assert.Equal(directItem.InstanceId, direct.Attachment?.InstanceId);
        Assert.Same(directClient, session.Current);
        using var error = JsonDocument.Parse(exception.Message);
        Assert.Equal("attachment-changed", error.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Direct_Connection_Failure_After_Detach_Should_Supersede_An_Older_Wait()
    {
        await using var oldAgent = ReadyAgent();
        await using var replacementAgent = ReadyAgent();
        oldAgent.Start();
        replacementAgent.Start();
        var oldItem = Item("old", oldAgent);
        var replacementItem = Item("replacement", replacementAgent);
        var failedDirect = oldItem with
        {
            InstanceId = "failed-direct",
            ProcessName = "OtherApp",
            Connector = new ThrowingConnector(),
        };
        var source = new BlockingSecondScanSource(
            [oldItem],
            [oldItem, replacementItem],
            [failedDirect]);
        await using var session = new AgentSession(new CompositeAgentCatalog([source]));
        await session.AttachAsync(oldItem.InstanceId);
        var wait = session.AttachAsync(new AttachRequest(null, null, true, 1_000));
        await source.SecondScanStarted.Task.WaitAsync(TimeSpan.FromSeconds(1));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => session.AttachAsync(failedDirect.InstanceId));
        source.ReleaseSecondScan.TrySetResult();
        var exception = await Assert.ThrowsAsync<McpException>(() => wait);

        using var error = JsonDocument.Parse(exception.Message);
        Assert.Equal("attachment-changed", error.RootElement.GetProperty("code").GetString());
        Assert.Null(session.Current);
    }

    [Fact]
    public async Task Caller_Cancellation_Should_Remain_Cancellation()
    {
        await using var oldAgent = ReadyAgent();
        oldAgent.Start();
        var oldItem = Item("old", oldAgent);
        var source = new BlockingSecondScanSource([oldItem], [oldItem]);
        await using var session = new AgentSession(new CompositeAgentCatalog([source]));
        await session.AttachAsync(oldItem.InstanceId);
        using var cancellation = new CancellationTokenSource();
        var wait = session.AttachAsync(
            new AttachRequest(null, null, true, 45_000),
            cancellation.Token);
        await source.SecondScanStarted.Task.WaitAsync(TimeSpan.FromSeconds(1));

        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
    }

    private static FakeAgent ReadyAgent(bool logicalTree = false)
    {
        var capabilities = McpTestSupport.SampleCapabilities();
        if (logicalTree)
        {
            capabilities = capabilities with
            {
                Tools = new Dictionary<string, bool>(capabilities.Tools)
                {
                    ["tree.logical"] = true,
                },
            };
        }
        var agent = new FakeAgent(capabilities);
        agent.Handle(
            ProtocolMethods.GetTree,
            _ => new TreeResult(1, [], false, 0));
        return agent;
    }

    private static AgentCatalogItem Item(string instanceId, FakeAgent agent)
        => new(
            instanceId,
            "windows",
            "App",
            "Window",
            "avalonia",
            "11.3",
            DateTime.UtcNow,
            agent.Instance.Pid,
            agent.Instance.ProcessStartedUtc,
            null,
            null,
            agent.Instance.Token,
            new NamedPipeAgentConnector(agent.Instance.PipeName, agent.Instance.Pid));

    private sealed class ScriptedSource(params IReadOnlyList<AgentCatalogItem>[] snapshots)
        : IAgentCatalogSource
    {
        private int _index;

        public List<long> CallTimestamps { get; } = [];

        public ValueTask<IReadOnlyList<AgentCatalogItem>> ListAsync(
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (CallTimestamps) CallTimestamps.Add(Stopwatch.GetTimestamp());
            var index = Math.Min(Interlocked.Increment(ref _index) - 1, snapshots.Length - 1);
            return ValueTask.FromResult(snapshots[index]);
        }
    }

    private sealed class ThrowingConnector : IAgentConnector
    {
        public bool IsLocalWindowsProcess => false;

        public ValueTask<Stream> ConnectAsync(CancellationToken cancellationToken)
            => ValueTask.FromException<Stream>(new InvalidOperationException("connect failed"));
    }

    private sealed class BlockingSecondScanSource(
        IReadOnlyList<AgentCatalogItem> first,
        IReadOnlyList<AgentCatalogItem> second,
        IReadOnlyList<AgentCatalogItem>? concurrent = null)
        : IAgentCatalogSource
    {
        private int _calls;

        public TaskCompletionSource SecondScanStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource ReleaseSecondScan { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask<IReadOnlyList<AgentCatalogItem>> ListAsync(
            CancellationToken cancellationToken)
        {
            var call = Interlocked.Increment(ref _calls);
            if (call == 1) return first;
            if (call == 2)
            {
                SecondScanStarted.TrySetResult();
                await ReleaseSecondScan.Task.WaitAsync(cancellationToken);
                return second;
            }
            return concurrent ?? second;
        }
    }
}
