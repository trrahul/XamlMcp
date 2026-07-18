using System.Text.Json;
using ModelContextProtocol;
using XamlMcp.Protocol;
using XamlMcp.Server;
using Xunit;

namespace XamlMcp.Tests.Mcp;

public class AgentSessionTests
{
    private static CapabilitiesDto SampleCapabilities(int protocolVersion = ProtocolInfo.ProtocolVersion) => new(
        Product: "XamlMcp.Avalonia",
        ProductVersion: "0.1.0",
        ProtocolVersion: protocolVersion,
        FrameworkId: "avalonia",
        FrameworkVersion: "11.3.18",
        Tools: new Dictionary<string, bool> { ["tree"] = true });

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "xamlmcp-tests", Path.GetRandomFileName());
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void WriteDiscoveryFile(string directory, DiscoveryInstanceDto instance)
        => File.WriteAllText(
            Path.Combine(directory, $"{instance.Pid}.json"),
            JsonSerializer.Serialize(instance, InspectorJson.Options));

    /// <summary>Awaits <paramref name="attach"/> with a generous timeout so a dispose-after-connect
    /// deadlock regression fails fast instead of hanging the whole test run.</summary>
    private static async Task<CapabilitiesDto> AttachWithTimeout(AgentSession session, int pid)
    {
        var attach = session.AttachAsync(pid);
        var completed = await Task.WhenAny(attach, Task.Delay(TimeSpan.FromSeconds(10)));
        Assert.Same(attach, completed);
        return await attach;
    }

    [Fact]
    public async Task Attaching_To_A_Listed_Pid_Should_Connect_And_Report_Capabilities()
    {
        var directory = CreateTempDirectory();
        try
        {
            await using var agent = new FakeAgent(SampleCapabilities());
            agent.Start();
            WriteDiscoveryFile(directory, agent.Instance);

            await using var session = new AgentSession(directory);
            var capabilities = await session.AttachAsync(agent.Instance.Pid);

            Assert.Equal("XamlMcp.Avalonia", capabilities.Product);
            Assert.NotNull(session.Current);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Attaching_To_An_Unknown_Pid_Should_Throw_With_ListApps_Guidance()
    {
        var directory = CreateTempDirectory();
        try
        {
            await using var session = new AgentSession(directory);

            var exception = await Assert.ThrowsAsync<McpException>(
                () => session.AttachAsync(999_999));

            Assert.Contains("list-apps", exception.Message);
            Assert.Null(session.Current);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task A_Protocol_Version_Mismatch_Should_Detach_And_Throw_The_Mismatch_Message()
    {
        var directory = CreateTempDirectory();
        try
        {
            await using var agent = new FakeAgent(SampleCapabilities(protocolVersion: 999));
            agent.Start();
            WriteDiscoveryFile(directory, agent.Instance);

            await using var session = new AgentSession(directory);

            var exception = await Assert.ThrowsAsync<McpException>(
                () => session.AttachAsync(agent.Instance.Pid));

            Assert.Equal(ProtocolInfo.DescribeMismatch(999), exception.Message);
            Assert.Null(session.Current);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Reattaching_To_The_Same_Pid_Should_Replace_The_Client_Without_Deadlock()
    {
        var directory = CreateTempDirectory();
        try
        {
            await using var agent = new FakeAgent(SampleCapabilities());
            agent.Start();
            WriteDiscoveryFile(directory, agent.Instance);

            await using var session = new AgentSession(directory);

            await AttachWithTimeout(session, agent.Instance.Pid);
            var firstClient = session.Current;

            await AttachWithTimeout(session, agent.Instance.Pid);
            var secondClient = session.Current;

            Assert.NotNull(secondClient);
            Assert.NotSame(firstClient, secondClient);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Reattaching_Should_Replace_The_Previous_Client()
    {
        var directory = CreateTempDirectory();
        try
        {
            await using var agent1 = new FakeAgent(SampleCapabilities());
            agent1.Start();
            WriteDiscoveryFile(directory, agent1.Instance);

            await using var session = new AgentSession(directory);
            await session.AttachAsync(agent1.Instance.Pid);
            var firstClient = session.Current!;

            await using var agent2 = new FakeAgent(SampleCapabilities());
            agent2.Start();
            // Overwrites the same "<pid>.json" - agent1 and agent2 share Environment.ProcessId
            // (both are FakeAgents in this test process), but each has its own pipe and token.
            WriteDiscoveryFile(directory, agent2.Instance);

            await session.AttachAsync(agent2.Instance.Pid);
            var secondClient = session.Current;

            Assert.NotSame(firstClient, secondClient);
            Assert.True(firstClient.IsDead);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Require_Without_Attach_Should_Throw_Not_Attached()
    {
        var directory = CreateTempDirectory();
        try
        {
            await using var session = new AgentSession(directory);

            var exception = Assert.Throws<McpException>(() => session.Require());

            Assert.Contains("not-attached", exception.Message);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Disposing_The_Session_Should_Fail_Queued_Attaches_Cleanly()
    {
        var directory = CreateTempDirectory();
        try
        {
            var session = new AgentSession(directory);
            await session.DisposeAsync();

            // Must be the sanitized McpException the _disposed check produces, never the raw
            // ObjectDisposedException a disposed-out-from-under-it SemaphoreSlim would throw.
            var exception = await Assert.ThrowsAsync<McpException>(() => session.AttachAsync(1));

            Assert.Equal("The server is shutting down.", exception.Message);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task A_Failed_Pid_Lookup_Should_Preserve_The_Current_Attachment()
    {
        var directory = CreateTempDirectory();
        try
        {
            await using var agent = new FakeAgent(SampleCapabilities());
            agent.Handle("ping", _ => new { Ok = true });
            agent.Start();
            WriteDiscoveryFile(directory, agent.Instance);

            await using var session = new AgentSession(directory);
            await session.AttachAsync(agent.Instance.Pid);
            var originalClient = session.Current;

            await Assert.ThrowsAsync<McpException>(() => session.AttachAsync(999_999));

            Assert.Same(originalClient, session.Current);
            Assert.False(originalClient!.IsDead);

            var result = await session.Current!.CallAsync("ping", null);
            Assert.True(result.GetProperty("ok").GetBoolean());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task DetachIfCurrent_With_A_Stale_Client_Should_Not_Detach_The_Replacement()
    {
        var directory = CreateTempDirectory();
        try
        {
            await using var agent1 = new FakeAgent(SampleCapabilities());
            agent1.Start();
            WriteDiscoveryFile(directory, agent1.Instance);

            await using var session = new AgentSession(directory);
            await session.AttachAsync(agent1.Instance.Pid);
            var staleClient = session.Current!;

            await using var agent2 = new FakeAgent(SampleCapabilities());
            agent2.Start();
            WriteDiscoveryFile(directory, agent2.Instance);
            await session.AttachAsync(agent2.Instance.Pid);
            var currentClient = session.Current;

            await session.DetachIfCurrentAsync(staleClient);

            Assert.Same(currentClient, session.Current);
            Assert.False(currentClient!.IsDead);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
