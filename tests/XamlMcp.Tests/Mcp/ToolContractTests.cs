using System.Text.Json;
using ModelContextProtocol;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Server;
using XamlMcp.Server.Tools;
using Xunit;

namespace XamlMcp.Tests.Mcp;

/// <summary>
/// Contract tests for the MCP tool surface (M8 Task 3): tool classes are constructed directly
/// (the same way <see cref="ModelContextProtocol"/>'s DI activation would, but without a live
/// MCP session) against an <see cref="AgentSession"/> attached to a <see cref="FakeAgent"/>, so
/// wire shape and error translation are exercised without a real Avalonia app or MCP client.
/// </summary>
public class ToolContractTests
{
    private static CapabilitiesDto SampleCapabilities() => new(
        Product: "XamlMcp.Avalonia",
        ProductVersion: "0.1.0",
        ProtocolVersion: ProtocolInfo.ProtocolVersion,
        FrameworkId: "avalonia",
        FrameworkVersion: "11.3.18",
        Tools: new Dictionary<string, bool> { ["tree"] = true, ["styles"] = false });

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

    [Fact]
    public async Task ListApps_Should_Report_Exactly_The_Sanitized_Property_Set()
    {
        var directory = CreateTempDirectory();
        try
        {
            // Not Start()'d - list-apps only reads the discovery file and checks pid liveness
            // (this test process's own pid), it never dials the pipe. MainWindowTitle is
            // overridden to non-null so InspectorJson's WhenWritingNull policy does not hide it
            // from the property-name assertion below - it's still the DiscoveryInstanceDto the
            // AppCatalog match (pid) and secret-value assertions (token/pipe name) care about.
            await using var agent = new FakeAgent(SampleCapabilities());
            WriteDiscoveryFile(directory, agent.Instance with { MainWindowTitle = "Test App" });

            await using var session = new AgentSession(directory);
            var tools = new AppTools(session);

            var json = tools.ListApps();

            using var document = JsonDocument.Parse(json);
            var apps = document.RootElement.GetProperty("apps");
            Assert.Equal(1, apps.GetArrayLength());

            var app = apps[0];
            var propertyNames = app.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            var expected = new[] { "frameworkId", "frameworkVersion", "mainWindowTitle", "pid", "processName", "startedUtc" }
                .OrderBy(n => n, StringComparer.Ordinal).ToArray();
            Assert.Equal(expected, propertyNames);

            // Substring checks on key names alone prove nothing - assert the actual secret
            // VALUES from the discovery file appear nowhere in the serialized output.
            Assert.DoesNotContain(agent.Instance.Token, json);
            Assert.DoesNotContain(agent.Instance.PipeName, json);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Attach_Should_Return_The_Capability_Flags()
    {
        var directory = CreateTempDirectory();
        try
        {
            await using var agent = new FakeAgent(SampleCapabilities());
            agent.Start();
            WriteDiscoveryFile(directory, agent.Instance);

            await using var session = new AgentSession(directory);
            var tools = new AppTools(session);

            var json = await tools.Attach(agent.Instance.Pid, CancellationToken.None);

            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            Assert.Equal("XamlMcp.Avalonia", root.GetProperty("product").GetString());
            var tools_ = root.GetProperty("tools");
            Assert.True(tools_.GetProperty("tree").GetBoolean());
            Assert.False(tools_.GetProperty("styles").GetBoolean());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Tree_Should_Send_The_Wire_Request_And_Return_The_Result_Verbatim()
    {
        var directory = CreateTempDirectory();
        try
        {
            await using var agent = new FakeAgent(SampleCapabilities());
            var scripted = new { SnapshotId = 7L, Roots = Array.Empty<object>(), Truncated = false, TotalNodes = 0 };
            agent.Handle("getTree", _ => scripted);
            agent.Start();
            WriteDiscoveryFile(directory, agent.Instance);

            await using var session = new AgentSession(directory);
            await session.AttachAsync(agent.Instance.Pid);
            var tools = new InspectionTools(session);

            var json = await tools.Tree(scope: "logical", maxNodes: 250);

            var lastParams = agent.LastParams("getTree")!.Value;
            Assert.Equal("logical", lastParams.GetProperty("scope").GetString());
            Assert.Equal(250, lastParams.GetProperty("maxNodes").GetInt32());
            Assert.False(lastParams.TryGetProperty("root", out _));

            Assert.Equal(
                JsonSerializer.Serialize(scripted, InspectorJson.Options),
                json);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task A_Node_Scoped_Tool_Should_Build_The_Ref_From_SnapshotId_And_NodeId()
    {
        var directory = CreateTempDirectory();
        try
        {
            await using var agent = new FakeAgent(SampleCapabilities());
            agent.Handle("getProps", _ => new { Properties = Array.Empty<object>(), Patterns = Array.Empty<object>(), CommandSlots = Array.Empty<object>() });
            agent.Start();
            WriteDiscoveryFile(directory, agent.Instance);

            await using var session = new AgentSession(directory);
            await session.AttachAsync(agent.Instance.Pid);
            var tools = new InspectionTools(session);

            await tools.Props(snapshotId: 42, nodeId: 9);

            var lastParams = agent.LastParams("getProps")!.Value;
            var reference = lastParams.GetProperty("ref");
            Assert.Equal(42, reference.GetProperty("snapshotId").GetInt64());
            Assert.Equal(9, reference.GetProperty("nodeId").GetInt32());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task A_Typed_Agent_Error_Should_Surface_As_McpException_With_The_Code_Name()
    {
        var directory = CreateTempDirectory();
        try
        {
            await using var agent = new FakeAgent(SampleCapabilities());
            agent.Handle("getProps", _ =>
                throw new InspectorRpcException(InspectorErrorCode.StaleSnapshot, "Snapshot is stale; re-query."));
            agent.Start();
            WriteDiscoveryFile(directory, agent.Instance);

            await using var session = new AgentSession(directory);
            await session.AttachAsync(agent.Instance.Pid);
            var tools = new InspectionTools(session);

            var exception = await Assert.ThrowsAsync<McpException>(() => tools.Props(1, 1));

            Assert.StartsWith("stale-snapshot:", exception.Message);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task A_Dead_Agent_Should_Detach_And_Report_Agent_Disconnected()
    {
        var directory = CreateTempDirectory();
        try
        {
            var agent = new FakeAgent(SampleCapabilities());
            agent.Handle("getAssets", _ => new { Assets = Array.Empty<object>() });
            agent.Start();
            WriteDiscoveryFile(directory, agent.Instance);

            await using var session = new AgentSession(directory);
            await session.AttachAsync(agent.Instance.Pid);
            var tools = new InspectionTools(session);

            await agent.DisposeAsync();

            var exception = await Assert.ThrowsAsync<McpException>(() => tools.Assets());

            Assert.StartsWith("agent-disconnected:", exception.Message);
            Assert.Null(session.Current);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Calling_Before_Attach_Should_Report_Not_Attached()
    {
        var directory = CreateTempDirectory();
        try
        {
            await using var session = new AgentSession(directory);
            var tools = new InspectionTools(session);

            var exception = await Assert.ThrowsAsync<McpException>(() => tools.Assets());

            Assert.Contains("not-attached", exception.Message);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
