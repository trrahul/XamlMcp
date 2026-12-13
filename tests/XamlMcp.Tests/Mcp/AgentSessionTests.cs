using System.Text.Json;
using ModelContextProtocol;
using XamlMcp.Protocol;
using XamlMcp.Server;
using XamlMcp.Server.Catalog;
using Xunit;

namespace XamlMcp.Tests.Mcp;

public class AgentSessionTests
{
    /// <summary>Awaits the attach call with a generous timeout so a dispose-after-connect
    /// deadlock regression fails fast instead of hanging the whole test run.</summary>
    private static async Task<CapabilitiesDto> AttachWithTimeout(AgentSession session, int pid)
    {
        var attach = session.AttachAsync(pid);
        var completed = await Task.WhenAny(attach, Task.Delay(TimeSpan.FromSeconds(10)));
        Assert.Same(attach, completed);
        return await attach;
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("   ", 123)]
    public async Task Empty_Or_Whitespace_Instance_Id_Should_Fail_Selector_Validation(
        string instanceId,
        int? pid)
    {
        using var temp = new TempDiscoveryDirectory();
        await using var session = new AgentSession(temp.Path);

        var exception = await Assert.ThrowsAsync<McpException>(
            () => session.AttachAsync(new AttachSelector(instanceId, pid)));

        using var error = JsonDocument.Parse(exception.Message);
        Assert.Equal("invalid-query", error.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "correct-attach-arguments",
            error.RootElement.GetProperty("details").GetProperty("recommendedAction").GetString());
    }

    [Fact]
    public async Task Attaching_To_A_Listed_Pid_Should_Connect_And_Report_Capabilities()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        var capabilities = await session.AttachAsync(agent.Instance.Pid);

        Assert.Equal("XamlMcp.Avalonia", capabilities.Product);
        Assert.NotNull(session.Current);
    }

    [Fact]
    public async Task Attaching_To_An_Unknown_Pid_Should_Throw_With_ListApps_Guidance()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var session = new AgentSession(temp.Path);

        var exception = await Assert.ThrowsAsync<McpException>(
            () => session.AttachAsync(999_999));

        Assert.Contains("list-apps", exception.Message);
        Assert.Null(session.Current);
    }

    [Fact]
    public async Task A_Protocol_Version_Mismatch_Should_Detach_And_Throw_The_Mismatch_Message()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities(protocolVersion: 999));
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);

        var exception = await Assert.ThrowsAsync<McpException>(
            () => session.AttachAsync(agent.Instance.Pid));

        Assert.Equal(ProtocolInfo.DescribeMismatch(999), exception.Message);
        Assert.Null(session.Current);
    }

    [Fact]
    public async Task Reattaching_To_The_Same_Pid_Should_Replace_The_Client_Without_Deadlock()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("ping", _ => new { Ok = true });
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);

        await AttachWithTimeout(session, agent.Instance.Pid);
        var firstClient = session.Current;

        await AttachWithTimeout(session, agent.Instance.Pid);
        var secondClient = session.Current;

        Assert.NotNull(secondClient);
        Assert.NotSame(firstClient, secondClient);
        Assert.True(firstClient!.IsDead);
        var result = await secondClient.CallAsync("ping", null);
        Assert.True(result.GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task Reattaching_Should_Replace_The_Previous_Client()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent1 = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent1.Start();
        McpTestSupport.WriteInstance(temp.Path, agent1.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent1.Instance.Pid);
        var firstClient = session.Current!;

        await using var agent2 = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent2.Start();
        // Overwrites the same "<pid>.json" - agent1 and agent2 share Environment.ProcessId
        // (both are FakeAgents in this test process), but each has its own pipe and token.
        McpTestSupport.WriteInstance(temp.Path, agent2.Instance);

        await session.AttachAsync(agent2.Instance.Pid);
        var secondClient = session.Current;

        Assert.NotSame(firstClient, secondClient);
        Assert.True(firstClient.IsDead);
    }

    [Fact]
    public async Task Require_Without_Attach_Should_Throw_Not_Attached()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var session = new AgentSession(temp.Path);

        var exception = Assert.Throws<McpException>(() => session.Require());

        Assert.Contains("not-attached", exception.Message);
    }

    [Fact]
    public async Task Disposing_The_Session_Should_Fail_Queued_Attaches_Cleanly()
    {
        using var temp = new TempDiscoveryDirectory();

        var session = new AgentSession(temp.Path);
        await session.DisposeAsync();

        // Must be the sanitized McpException the _disposed check produces, never the raw
        // ObjectDisposedException a disposed-out-from-under-it SemaphoreSlim would throw.
        var exception = await Assert.ThrowsAsync<McpException>(() => session.AttachAsync(1));

        Assert.Equal("The server is shutting down.", exception.Message);
    }

    [Fact]
    public async Task A_Failed_Pid_Lookup_Should_Preserve_The_Current_Attachment()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("ping", _ => new { Ok = true });
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var originalClient = session.Current;

        await Assert.ThrowsAsync<McpException>(() => session.AttachAsync(999_999));

        Assert.Same(originalClient, session.Current);
        Assert.False(originalClient!.IsDead);

        var result = await session.Current!.CallAsync("ping", null);
        Assert.True(result.GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task DetachIfCurrent_With_A_Stale_Client_Should_Not_Detach_The_Replacement()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent1 = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent1.Start();
        McpTestSupport.WriteInstance(temp.Path, agent1.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent1.Instance.Pid);
        var staleClient = session.Current!;

        await using var agent2 = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent2.Start();
        McpTestSupport.WriteInstance(temp.Path, agent2.Instance);
        await session.AttachAsync(agent2.Instance.Pid);
        var currentClient = session.Current;

        await session.DetachIfCurrentAsync(staleClient);

        Assert.Same(currentClient, session.Current);
        Assert.False(currentClient!.IsDead);
    }
}
