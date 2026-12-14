using System.ComponentModel;
using System.Reflection;
using System.Text;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Server;
using XamlMcp.Server.Tools;
using XamlMcp.Tests.Shared;
using Xunit;

namespace XamlMcp.Tests.Mcp;

/// <summary>
/// Contract tests for the MCP tool surface: tool classes are constructed directly (the same way
/// <see cref="ModelContextProtocol"/>'s DI activation would, but without a live MCP session)
/// against an <see cref="AgentSession"/> attached to a <see cref="FakeAgent"/>, so wire shape
/// and error translation are exercised without a real Avalonia app or MCP client.
/// </summary>
public class ToolContractTests
{
    [Fact]
    public void Node_Tools_Should_Expose_One_Structured_Target_And_No_Flat_Reference()
    {
        var methods = new[]
        {
            typeof(InspectionTools).GetMethod(nameof(InspectionTools.Tree))!,
            typeof(InspectionTools).GetMethod(nameof(InspectionTools.Ancestors))!,
            typeof(InspectionTools).GetMethod(nameof(InspectionTools.Props))!,
            typeof(InspectionTools).GetMethod(nameof(InspectionTools.Styles))!,
            typeof(InspectionTools).GetMethod(nameof(InspectionTools.PseudoClasses))!,
            typeof(InspectionTools).GetMethod(nameof(InspectionTools.Bindings))!,
            typeof(InspectionTools).GetMethod(nameof(InspectionTools.Resources))!,
            typeof(InspectionTools).GetMethod(nameof(InspectionTools.Screenshot))!,
            typeof(InspectionTools).GetMethod(nameof(InspectionTools.WaitFor))!,
            typeof(InteractionTools).GetMethod(nameof(InteractionTools.SetProp))!,
            typeof(InteractionTools).GetMethod(nameof(InteractionTools.PseudoClass))!,
            typeof(InteractionTools).GetMethod(nameof(InteractionTools.Input))!,
            typeof(InteractionTools).GetMethod(nameof(InteractionTools.Action))!,
        };

        foreach (var method in methods)
        {
            var parameters = method.GetParameters();
            Assert.DoesNotContain(parameters, parameter => parameter.Name is "snapshotId" or "nodeId");
            Assert.Equal(
                typeof(TargetDto),
                Assert.Single(parameters, parameter => parameter.Name == "target").ParameterType);
        }
    }

    [Fact]
    public async Task ListApps_Should_Report_Exactly_The_Sanitized_Property_Set()
    {
        using var temp = new TempDiscoveryDirectory();

        // Not Start()'d - list-apps only reads the discovery file and checks pid liveness
        // (this test process's own pid), it never dials the pipe. MainWindowTitle is
        // overridden to non-null so InspectorJson's WhenWritingNull policy does not hide it
        // from the property-name assertion below - it's still the DiscoveryInstanceDto the
        // AppCatalog match (pid) and secret-value assertions (token/pipe name) care about.
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        McpTestSupport.WriteInstance(temp.Path, agent.Instance with { MainWindowTitle = "Test App" });

        await using var session = new AgentSession(temp.Path);
        var tools = new AppTools(session);

        var json = await tools.ListAppsAsync(CancellationToken.None);

        using var document = JsonDocument.Parse(json);
        var apps = document.RootElement.GetProperty("apps");
        Assert.Equal(1, apps.GetArrayLength());

        var app = apps[0];
        var propertyNames = app.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        var expected = new[]
        {
            "frameworkId", "frameworkVersion", "instanceId", "mainWindowTitle", "pid",
            "platform", "processName", "startedUtc",
        }
            .OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(expected, propertyNames);

        // Substring checks on key names alone prove nothing - assert the actual secret
        // VALUES from the discovery file appear nowhere in the serialized output.
        Assert.DoesNotContain(agent.Instance.Token, json);
        Assert.DoesNotContain(agent.Instance.PipeName, json);
    }

    [Fact]
    public async Task Attach_Should_Return_The_Capability_Flags()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        var tools = new AppTools(session);

        var json = await tools.Attach(agent.Instance.Pid, CancellationToken.None);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal("XamlMcp.Avalonia", root.GetProperty("product").GetString());
        var tools_ = root.GetProperty("tools");
        Assert.True(tools_.GetProperty("tree").GetBoolean());
        Assert.False(tools_.GetProperty("styles").GetBoolean());
        var attachment = root.GetProperty("attachment");
        Assert.False(attachment.GetProperty("replacement").GetBoolean());
        Assert.StartsWith("desktop-", attachment.GetProperty("instanceId").GetString());
    }

    [Fact]
    public async Task Detach_Should_Release_The_Current_Agent()
    {
        using var temp = new TempDiscoveryDirectory();
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);
        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);

        var json = await new AppTools(session).Detach();

        Assert.Null(session.Current);
        Assert.True(JsonDocument.Parse(json).RootElement.GetProperty("detached").GetBoolean());
    }

    [Fact]
    public async Task Attach_Should_Accept_The_Opaque_Instance_Id_From_ListApps()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        var tools = new AppTools(session);
        using var list = JsonDocument.Parse(await tools.ListAppsAsync(CancellationToken.None));
        var instanceId = list.RootElement.GetProperty("apps")[0]
            .GetProperty("instanceId").GetString();

        var json = await tools.Attach(
            instanceId,
            pid: null,
            cancellationToken: CancellationToken.None);

        using var document = JsonDocument.Parse(json);
        Assert.Equal("XamlMcp.Avalonia", document.RootElement.GetProperty("product").GetString());
    }

    [Theory]
    [InlineData(null, null, false, null)]
    [InlineData("instance", 123, false, null)]
    [InlineData("instance", null, true, null)]
    [InlineData("instance", null, false, 1_000)]
    [InlineData(null, null, true, 999)]
    [InlineData(null, null, true, 45_001)]
    public async Task Attach_Should_Reject_Invalid_Argument_Forms(
        string? instanceId,
        int? pid,
        bool waitForReplacement,
        int? timeoutMs)
    {
        using var temp = new TempDiscoveryDirectory();
        await using var session = new AgentSession(temp.Path);
        var tools = new AppTools(session);

        var exception = await Assert.ThrowsAsync<McpException>(() => tools.Attach(
            instanceId,
            pid,
            waitForReplacement,
            timeoutMs,
            CancellationToken.None));

        using var error = JsonDocument.Parse(exception.Message);
        Assert.Equal("invalid-query", error.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "correct-attach-arguments",
            error.RootElement.GetProperty("details").GetProperty("recommendedAction").GetString());
    }

    [Fact]
    public async Task Replacement_Attach_Without_An_Anchor_Should_Return_Typed_Remediation()
    {
        using var temp = new TempDiscoveryDirectory();
        await using var session = new AgentSession(temp.Path);
        var tools = new AppTools(session);

        var exception = await Assert.ThrowsAsync<McpException>(() => tools.Attach(
            waitForReplacement: true,
            cancellationToken: CancellationToken.None));

        using var error = JsonDocument.Parse(exception.Message);
        Assert.Equal("replacement-no-anchor", error.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "list-apps-then-attach",
            error.RootElement.GetProperty("details").GetProperty("recommendedAction").GetString());
    }

    [Fact]
    public async Task Tree_Should_Send_The_Wire_Request_And_Return_The_Result_Verbatim()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        var scripted = new { SnapshotId = 7L, Roots = Array.Empty<object>(), Truncated = false, TotalNodes = 0 };
        agent.Handle("getTree", _ => scripted);
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InspectionTools(session);

        var json = await tools.Tree(scope: "logical", profile: "semantic", maxNodes: 250);

        var lastParams = agent.LastParams("getTree")!.Value;
        Assert.Equal("logical", lastParams.GetProperty("scope").GetString());
        Assert.Equal("semantic", lastParams.GetProperty("profile").GetString());
        Assert.Equal(250, lastParams.GetProperty("maxNodes").GetInt32());
        Assert.False(lastParams.TryGetProperty("root", out _));

        Assert.Equal(
            JsonSerializer.Serialize(scripted, InspectorJson.Options),
            json);
    }

    [Fact]
    public async Task A_Node_Scoped_Tool_Should_Build_The_Ref_From_SnapshotId_And_NodeId()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("getProps", _ => new { Properties = Array.Empty<object>(), Patterns = Array.Empty<object>(), CommandSlots = Array.Empty<object>() });
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InspectionTools(session);

        await tools.Props(new TargetDto { SnapshotId = 42, NodeId = 9 });

        var lastParams = agent.LastParams("getProps")!.Value;
        var reference = lastParams.GetProperty("target");
        Assert.Equal(42, reference.GetProperty("snapshotId").GetInt64());
        Assert.Equal(9, reference.GetProperty("nodeId").GetInt32());
    }

    [Fact]
    public async Task PseudoClasses_Should_Forward_The_Target_And_Return_The_Result_Verbatim()
    {
        using var temp = new TempDiscoveryDirectory();
        var capabilities = McpTestSupport.SampleCapabilities() with
        {
            Tools = new Dictionary<string, bool> { ["pseudo-classes"] = true },
        };
        await using var agent = new FakeAgent(capabilities);
        var scripted = new PseudoClassesResult([new(":pressed", false, true)], Truncated: false);
        agent.Handle(ProtocolMethods.GetPseudoClasses, _ => scripted);
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);
        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);

        var json = await new InspectionTools(session).PseudoClasses(new TargetDto { SnapshotId = 42, NodeId = 9 });

        var target = agent.LastParams(ProtocolMethods.GetPseudoClasses)!.Value.GetProperty("target");
        Assert.Equal(42, target.GetProperty("snapshotId").GetInt64());
        Assert.Equal(9, target.GetProperty("nodeId").GetInt32());
        Assert.Equal(JsonSerializer.Serialize(scripted, InspectorJson.Options), json);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PseudoClasses_Should_Reject_A_Disabled_Or_Older_Agent_Before_Sending_A_Request(bool advertised)
    {
        using var temp = new TempDiscoveryDirectory();
        var capabilities = McpTestSupport.SampleCapabilities() with
        {
            Tools = advertised ? new Dictionary<string, bool> { ["pseudo-classes"] = false } : new Dictionary<string, bool>(),
        };
        await using var agent = new FakeAgent(capabilities);
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);
        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);

        var exception = await Assert.ThrowsAsync<McpException>(() => new InspectionTools(session).PseudoClasses(
            new TargetDto { SnapshotId = 42, NodeId = 9 }));

        Assert.Contains("unsupported-capability: pseudo-classes", exception.Message, StringComparison.Ordinal);
        // Enforce the gate at dispatch even if a different client was checked by the caller.
        var request = new TargetRequest { Target = new TargetDto { SnapshotId = 42, NodeId = 9 } };
        var dispatch = await Assert.ThrowsAsync<McpException>(() => ToolCall.CallElementAsync(
            session, ProtocolMethods.GetPseudoClasses, request, CancellationToken.None));
        Assert.Contains("unsupported-capability: pseudo-classes", dispatch.Message, StringComparison.Ordinal);
        Assert.Null(agent.LastParams(ProtocolMethods.GetPseudoClasses));
    }

    [Fact]
    public async Task Bindings_Should_Forward_The_Target_And_Return_The_Result_Verbatim()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        var scripted = new
        {
            Bindings = Array.Empty<object>(),
            DataContext = new { Origin = "unset", Type = (string?)null, InheritedFrom = (object?)null },
            Template = new { TemplatedParent = (object?)null, Slots = Array.Empty<object>() },
            Degraded = false,
            Gaps = Array.Empty<object>(),
        };
        agent.Handle(ProtocolMethods.GetBindings, _ => scripted);
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InspectionTools(session);

        var json = await tools.Bindings(new TargetDto { SnapshotId = 42, NodeId = 9 });

        var target = agent.LastParams(ProtocolMethods.GetBindings)!.Value.GetProperty("target");
        Assert.Equal(42, target.GetProperty("snapshotId").GetInt64());
        Assert.Equal(9, target.GetProperty("nodeId").GetInt32());
        Assert.Equal(JsonSerializer.Serialize(scripted, InspectorJson.Options), json);
    }

    [Fact]
    public async Task A_Typed_Agent_Error_Should_Surface_As_McpException_With_The_Code_Name()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("getProps", _ =>
            throw new InspectorRpcException(InspectorErrorCode.StaleSnapshot, "Snapshot is stale; re-query."));
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InspectionTools(session);

        var exception = await Assert.ThrowsAsync<McpException>(() => tools.Props(
            new TargetDto { SnapshotId = 1, NodeId = 1 }));

        Assert.StartsWith("stale-snapshot:", exception.Message);
    }

    [Fact]
    public async Task Ambiguous_Target_Should_Surface_As_A_Parseable_Mcp_Error_Envelope()
    {
        using var temp = new TempDiscoveryDirectory();
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("getProps", _ => throw new InspectorRpcException(
            InspectorErrorCode.AmbiguousTarget,
            "locator matched 2 nodes",
            new { totalMatches = 2, candidates = Array.Empty<object>() }));
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);
        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);

        var exception = await Assert.ThrowsAsync<McpException>(() =>
            new InspectionTools(session).Props(new TargetDto { Name = "duplicate" }));

        using var envelope = JsonDocument.Parse(exception.Message);
        Assert.Equal("ambiguous-target", envelope.RootElement.GetProperty("code").GetString());
        Assert.Equal("locator matched 2 nodes", envelope.RootElement.GetProperty("message").GetString());
        Assert.Equal(2, envelope.RootElement.GetProperty("details").GetProperty("totalMatches").GetInt32());
    }

    [Fact]
    public async Task A_Dead_Agent_Should_Detach_And_Report_Agent_Disconnected()
    {
        using var temp = new TempDiscoveryDirectory();

        var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("getAssets", _ => new { Assets = Array.Empty<object>() });
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InspectionTools(session);

        await agent.DisposeAsync();

        var exception = await Assert.ThrowsAsync<McpException>(() => tools.Assets());

        Assert.StartsWith("agent-disconnected:", exception.Message);
        Assert.Null(session.Current);
    }

    [Fact]
    public async Task Cancelling_A_Wait_MidFlight_Should_Detach_The_Poisoned_Session()
    {
        using var temp = new TempDiscoveryDirectory();
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        using var entered = new ManualResetEventSlim();
        agent.HandleCancelable(ProtocolMethods.WaitFor, (_, connectionCancellation) =>
        {
            entered.Set();
            connectionCancellation.WaitHandle.WaitOne();
            return null;
        });
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);
        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InspectionTools(session);
        using var cancellation = new CancellationTokenSource();

        var pending = tools.WaitFor(
            new TargetDto { Name = "target" },
            WaitCondition.Exists,
            timeoutMs: 5_000,
            cancellationToken: cancellation.Token);
        Assert.True(entered.Wait(TimeSpan.FromSeconds(2)));
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.Null(session.Current);
    }

    [Fact]
    public async Task Calling_Before_Attach_Should_Report_Not_Attached()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var session = new AgentSession(temp.Path);
        var tools = new InspectionTools(session);

        var exception = await Assert.ThrowsAsync<McpException>(() => tools.Assets());

        Assert.Contains("not-attached", exception.Message);
    }

    [Fact]
    public async Task Ancestors_Should_Send_The_Bare_NodeRef_Not_Wrapped()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("getAncestors", _ => new AncestorsResult(5, Array.Empty<TreeNodeDto>()));
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InspectionTools(session);

        await tools.Ancestors(new TargetDto { SnapshotId = 5, NodeId = 9 });

        var lastParams = agent.LastParams("getAncestors")!.Value;
        Assert.Equal(5, lastParams.GetProperty("target").GetProperty("snapshotId").GetInt64());
        Assert.Equal(9, lastParams.GetProperty("target").GetProperty("nodeId").GetInt32());
        Assert.False(lastParams.TryGetProperty("ref", out _));
    }

    [Fact]
    public async Task Screenshot_Should_Return_An_Image_Content_Block_Not_Text()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        var pngBytes = new byte[] { 1, 2, 3, 4, 5 };
        agent.Handle("screenshot", _ => new ScreenshotResult("png", 10, 20, 1.5, pngBytes));
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InspectionTools(session);

        var blocks = (await tools.Screenshot()).ToArray();

        var image = Assert.IsType<ImageContentBlock>(blocks[0]);
        Assert.Equal("image/png", image.MimeType);
        Assert.Equal(pngBytes, image.DecodedData.ToArray());

        var metadata = Assert.IsType<TextContentBlock>(blocks[1]);
        using var metadataJson = JsonDocument.Parse(metadata.Text);
        Assert.Equal("png", metadataJson.RootElement.GetProperty("format").GetString());
        Assert.Equal(10, metadataJson.RootElement.GetProperty("pixelWidth").GetInt32());
        Assert.Equal(20, metadataJson.RootElement.GetProperty("pixelHeight").GetInt32());
        Assert.Equal(1.5, metadataJson.RootElement.GetProperty("scaling").GetDouble());
    }

    [Fact]
    public async Task OpenAsset_Should_Return_Image_Text_Or_Base64_By_Content_Type()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InspectionTools(session);

        var pngBytes = new byte[] { 9, 9, 9 };
        agent.Handle("openAsset", _ => new OpenAssetResult("avares://x/icon.png", "image/png", pngBytes.Length, pngBytes));
        var imageBlocks = (await tools.OpenAsset("avares://x/icon.png")).ToArray();
        var image = Assert.IsType<ImageContentBlock>(imageBlocks[0]);
        Assert.Equal("image/png", image.MimeType);
        Assert.Equal(pngBytes, image.DecodedData.ToArray());

        var textBytes = Encoding.UTF8.GetBytes("hello world");
        agent.Handle("openAsset", _ => new OpenAssetResult("avares://x/readme.txt", "text/plain; charset=utf-8", textBytes.Length, textBytes));
        var textBlocks = (await tools.OpenAsset("avares://x/readme.txt")).ToArray();
        var text = Assert.IsType<TextContentBlock>(textBlocks[0]);
        Assert.Equal("hello world", text.Text);

        var xamlBytes = Encoding.UTF8.GetBytes("<UserControl/>");
        agent.Handle("openAsset", _ => new OpenAssetResult("avares://x/App.axaml", "application/xaml+xml", xamlBytes.Length, xamlBytes));
        var xamlBlocks = (await tools.OpenAsset("avares://x/App.axaml")).ToArray();
        var xaml = Assert.IsType<TextContentBlock>(xamlBlocks[0]);
        Assert.Equal("<UserControl/>", xaml.Text);

        var binBytes = new byte[] { 0xDE, 0xAD, 0xBE, 0xEF };
        agent.Handle("openAsset", _ => new OpenAssetResult("avares://x/blob.bin", "application/octet-stream", binBytes.Length, binBytes));
        var binBlocks = (await tools.OpenAsset("avares://x/blob.bin")).ToArray();
        var fallback = Assert.IsType<TextContentBlock>(binBlocks[0]);
        using var fallbackJson = JsonDocument.Parse(fallback.Text);
        Assert.Equal("base64", fallbackJson.RootElement.GetProperty("encoding").GetString());
        Assert.Equal(Convert.ToBase64String(binBytes), fallbackJson.RootElement.GetProperty("data").GetString());
    }

    [Fact]
    public async Task SetProp_Should_Build_The_ValueDto_Wire_Shape()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("setProp", _ => new SetPropResult(new ValueDto(ValueKind.String, "hello", null, null, false), "LocalValue"));
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InteractionTools(session);

        await tools.SetProp(Target(1, 2), name: "Text", value: "hello");

        var lastParams = agent.LastParams("setProp")!.Value;
        var value = lastParams.GetProperty("value");
        Assert.Equal("string", value.GetProperty("kind").GetString());
        Assert.Equal("hello", value.GetProperty("text").GetString());

        await tools.SetProp(Target(1, 2), name: "Text", value: "irrelevant", unset: true);
        var unsetParams = agent.LastParams("setProp")!.Value;
        Assert.Equal("unset", unsetParams.GetProperty("value").GetProperty("kind").GetString());
    }

    [Fact]
    public async Task SetProp_With_A_Numeric_ValueKind_Should_Report_Invalid_Query()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("setProp", _ => new SetPropResult(new ValueDto(ValueKind.String, "hello", null, null, false), "LocalValue"));
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InteractionTools(session);

        // "20" parses cleanly via Enum.TryParse (there is no 20th member, but the numeric
        // overload never checks that) into an undefined ValueKind - a caller typo must not
        // silently become an arbitrary undefined member on the wire.
        var exception = await Assert.ThrowsAsync<McpException>(
            () => tools.SetProp(Target(1, 2), name: "Text", value: "x", valueKind: "20"));

        Assert.StartsWith("invalid-query: unknown valueKind", exception.Message);
    }

    [Fact]
    public async Task SetProp_With_A_Composite_ValueKind_Should_Report_Invalid_Query()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("setProp", _ => new SetPropResult(new ValueDto(ValueKind.String, "hello", null, null, false), "LocalValue"));
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InteractionTools(session);

        // Enum.TryParse accepts comma-separated member lists even for non-[Flags] enums,
        // summing the values - "Boolean, Number" combines to a DEFINED member, so the
        // IsDefined guard alone waves it through. A composite kind is never a valid input.
        var exception = await Assert.ThrowsAsync<McpException>(
            () => tools.SetProp(Target(1, 2), name: "Text", value: "x", valueKind: "Boolean, Number"));

        Assert.StartsWith("invalid-query: unknown valueKind", exception.Message);
    }

    [Fact]
    public async Task SetProp_With_ValueKind_Unset_Should_Report_Invalid_Query_Pointing_To_The_Unset_Parameter()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("setProp", _ => new SetPropResult(new ValueDto(ValueKind.String, "hello", null, null, false), "LocalValue"));
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InteractionTools(session);

        // valueKind: "unset" is a defined ValueKind member (the wire marker ClearValue
        // writes), so Enum.TryParse/IsDefined alone would wave it through - the caller meant
        // the unset parameter, not this kind, and must be told so explicitly.
        var exception = await Assert.ThrowsAsync<McpException>(
            () => tools.SetProp(Target(1, 2), name: "Text", value: "x", valueKind: "unset"));

        Assert.StartsWith("invalid-query:", exception.Message);
        Assert.Contains("unset", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("unset: true", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SetProp_With_A_Differently_Cased_ValueKind_Should_Still_Be_Accepted()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("setProp", _ => new SetPropResult(new ValueDto(ValueKind.String, "hello", null, null, false), "LocalValue"));
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InteractionTools(session);

        await tools.SetProp(Target(1, 2), name: "Text", value: "hello", valueKind: "String");

        var lastParams = agent.LastParams("setProp")!.Value;
        Assert.Equal("string", lastParams.GetProperty("value").GetProperty("kind").GetString());
    }

    [Fact]
    public async Task OpenAsset_With_A_Null_ContentType_Should_Fall_Back_To_Base64()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InspectionTools(session);

        var bytes = new byte[] { 1, 2, 3 };
        // InspectorJson.Options ignores null when writing (WhenWritingNull), so an explicit
        // null and an omitted contentType property both put nothing on the wire - either way
        // OpenAssetResult.ContentType deserializes to null here.
        agent.Handle("openAsset", _ => new
        {
            Uri = "avares://x/blob",
            ContentType = (string?)null,
            Length = bytes.Length,
            Data = bytes,
        });

        var blocks = (await tools.OpenAsset("avares://x/blob")).ToArray();

        var fallback = Assert.IsType<TextContentBlock>(blocks[0]);
        using var fallbackJson = JsonDocument.Parse(fallback.Text);
        Assert.Equal("base64", fallbackJson.RootElement.GetProperty("encoding").GetString());
        Assert.Equal(Convert.ToBase64String(bytes), fallbackJson.RootElement.GetProperty("data").GetString());
    }

    [Fact]
    public async Task Input_Should_Forward_Observe_Options()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("input", _ => new InputResult("routed", "click", "Button", "Ok"));
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InteractionTools(session);

        await tools.Input(
            kind: "click", target: Target(1, 2),
            observe: false, settleMs: 0, snapshot: "window", pixelHash: true);

        var lastParams = agent.LastParams("input")!.Value;
        var observe = lastParams.GetProperty("observe");
        Assert.False(observe.GetProperty("enabled").GetBoolean());
        Assert.Equal(0, observe.GetProperty("settleMs").GetInt32());
        Assert.Equal("window", observe.GetProperty("snapshot").GetString());
        Assert.True(observe.GetProperty("pixelHash").GetBoolean());

        await tools.Input(kind: "click", target: Target(1, 2));
        var defaultParams = agent.LastParams("input")!.Value;
        Assert.False(defaultParams.TryGetProperty("observe", out _));
    }

    [Theory]
    [InlineData(true, "routed")]
    [InlineData(false, "raw")]
    public async Task Input_Should_Select_An_Omitted_Mechanism_From_Capabilities(
        bool routedSupported,
        string expected)
    {
        using var temp = new TempDiscoveryDirectory();
        var tools = new Dictionary<string, bool>
        {
            ["input"] = true,
            ["input-routed"] = routedSupported,
            ["input-raw"] = true,
        };
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities() with { Tools = tools });
        agent.Handle("input", request => new InputResult(
            request!.Value.GetProperty("mechanism").GetString()!, "click", null, null));
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);
        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);

        await new InteractionTools(session).Input(kind: "click", target: Target(1, 2));

        Assert.Equal(expected, agent.LastParams("input")!.Value.GetProperty("mechanism").GetString());
    }

    [Theory]
    [InlineData("routed")]
    [InlineData("raw")]
    public async Task Input_Should_Preserve_An_Explicit_Mechanism(string mechanism)
    {
        using var temp = new TempDiscoveryDirectory();
        var capabilityTools = new Dictionary<string, bool>
        {
            ["input"] = true,
            ["input-routed"] = false,
            ["input-raw"] = true,
        };
        await using var agent = new FakeAgent(
            McpTestSupport.SampleCapabilities() with { Tools = capabilityTools });
        agent.Handle("input", _ => new InputResult(mechanism, "click", null, null));
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);
        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);

        await new InteractionTools(session).Input(
            kind: "click", target: Target(1, 2), mechanism: mechanism);

        Assert.Equal(
            mechanism,
            agent.LastParams("input")!.Value.GetProperty("mechanism").GetString());
    }

    [Fact]
    public async Task Failures_Should_Forward_The_Attachment_Cursor_And_Page_Bound()
    {
        using var temp = new TempDiscoveryDirectory();
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle(ProtocolMethods.GetFailures, _ => new FailuresResult(
            new FailureCursorDto("scope-a", 8),
            [new FailureEntryDto(8, DateTimeOffset.UnixEpoch, "binding", "path-error", "missing", null)],
            1,
            false));
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);
        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);

        var json = await new InspectionTools(session).Failures(
            new FailureCursorDto("scope-a", 7),
            categories: ["path-error"],
            maxEntries: 25);

        var request = agent.LastParams(ProtocolMethods.GetFailures)!.Value;
        Assert.Equal("scope-a", request.GetProperty("cursor").GetProperty("scope").GetString());
        Assert.Equal(7, request.GetProperty("cursor").GetProperty("version").GetInt64());
        Assert.Equal("path-error", request.GetProperty("categories")[0].GetString());
        Assert.Equal(25, request.GetProperty("maxEntries").GetInt32());
        Assert.Contains("path-error", json);
    }

    [Fact]
    public void The_Server_Should_Expose_Exactly_The_Design_Tool_Surface()
    {
        var expected = new[]
        {
            "list-apps", "attach", "detach", "tree", "search", "ancestors", "props", "set-prop", "styles", "bindings", "failures",
            "resources", "pseudo-class", "pseudo-classes", "screenshot", "wait-for", "hit-test", "input", "action", "assets", "open-asset",
        };

        Assert.Equal(
            expected.OrderBy(n => n, StringComparer.Ordinal),
            ToolNames().OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact]
    public void Shared_Live_Tool_Surface_Should_Reflect_The_Server_Declarations()
        => Assert.Equal(
            ToolNames().OrderBy(name => name, StringComparer.Ordinal),
            McpToolSurface.Names.OrderBy(name => name, StringComparer.Ordinal));

    [Fact]
    public void Every_Mutating_Tool_Description_Should_Carry_The_Section_Caveats()
    {
        var descriptions = ToolDescriptions();

        foreach (var name in new[] { "set-prop", "pseudo-class", "input", "action" })
        {
            var description = descriptions[name];
            Assert.Contains("settleMs", description);
            Assert.Contains("outcome-indeterminate", description);
            Assert.Contains("current and previous three snapshots", description);
            Assert.DoesNotContain("invalidates every previously issued nodeId", description);
        }

        Assert.Contains("current and previous three snapshots", descriptions["tree"]);
        Assert.Contains("current and previous three snapshots", descriptions["search"]);

        Assert.Contains("top-level root", descriptions["input"]);

        var screenshot = descriptions["screenshot"];
        Assert.Contains("GPU", screenshot);
        Assert.Contains("popups", screenshot, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("local-origin", screenshot);
    }

    [Fact]
    public void Public_Tool_Descriptions_Should_Use_Framework_Neutral_Protocol_Terms()
    {
        var allDescriptions = ToolMethods()
            .SelectMany(method =>
                new[] { method.GetCustomAttribute<DescriptionAttribute>()?.Description }
                    .Concat(method.GetParameters().Select(parameter =>
                        parameter.GetCustomAttribute<DescriptionAttribute>()?.Description)))
            .Where(description => description is not null)
            .Cast<string>()
            .ToArray();

        Assert.All(allDescriptions, description =>
        {
            Assert.DoesNotContain("Avalonia", description, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("avares:", description, StringComparison.OrdinalIgnoreCase);
        });

        Assert.Contains(
            "protocol key name",
            ParameterDescription(typeof(InteractionTools), nameof(InteractionTools.Input), "key"),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "unsupported-capability",
            ParameterDescription(typeof(InteractionTools), nameof(InteractionTools.Input), "key"),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "attached framework's property system",
            ParameterDescription(typeof(InteractionTools), nameof(InteractionTools.SetProp), "name"),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "opaque",
            ToolDescriptions()["assets"],
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "passed unchanged",
            ParameterDescription(typeof(InspectionTools), nameof(InspectionTools.OpenAsset), "uri"),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "nearest framework resource scopes, then application resources",
            ToolDescriptions()["resources"],
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Screenshot_With_A_Partial_Ref_Should_Report_Invalid_Query()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InspectionTools(session);

        var exception = await Assert.ThrowsAsync<McpException>(() => tools.Screenshot(
            target: new TargetDto { SnapshotId = 5 }));

        Assert.StartsWith("invalid-query:", exception.Message);
    }

    [Fact]
    public async Task WaitFor_Should_Forward_The_Typed_Wait_Request()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("waitFor", _ => new WaitForResult(
            true,
            new NodeRef(7, 3),
            new WaitObservedStateDto(true, new NodeRef(7, 3), true, true, false, null, 1, Array.Empty<TargetCandidateDto>())));
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InspectionTools(session);

        await tools.WaitFor(
            new TargetDto { Name = "ready" },
            WaitCondition.Property,
            new WaitPropertyPredicateDto(
                "Control", "Text", WaitPropertyOperator.Contains,
                new ValueDto(ValueKind.String, "done", null, null, false)),
            timeoutMs: 1234,
            pollIntervalMs: 75);

        var request = agent.LastParams("waitFor")!.Value;
        Assert.Equal("ready", request.GetProperty("target").GetProperty("name").GetString());
        Assert.Equal("property", request.GetProperty("condition").GetString());
        Assert.Equal(1234, request.GetProperty("timeoutMs").GetInt32());
        Assert.Equal(75, request.GetProperty("pollIntervalMs").GetInt32());
        var predicate = request.GetProperty("property");
        Assert.Equal("Control", predicate.GetProperty("owner").GetString());
        Assert.Equal("contains", predicate.GetProperty("operator").GetString());
        Assert.Equal("done", predicate.GetProperty("value").GetProperty("text").GetString());
    }

    [Fact]
    public async Task HitTest_Should_Forward_Root_And_Logical_Coordinates()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("hitTest", _ => new HitTestResult(8, 1.25, Array.Empty<VisualMapEntryDto>()));
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InspectionTools(session);

        await tools.HitTest(12.5, 8.25, new TargetDto { SnapshotId = 6, NodeId = 4 });

        var request = agent.LastParams("hitTest")!.Value;
        Assert.Equal(12.5, request.GetProperty("x").GetDouble());
        Assert.Equal(8.25, request.GetProperty("y").GetDouble());
        Assert.Equal(6, request.GetProperty("root").GetProperty("snapshotId").GetInt64());
        Assert.Equal(4, request.GetProperty("root").GetProperty("nodeId").GetInt32());
    }

    [Fact]
    public async Task Screenshot_With_Node_Map_Should_Forward_The_Option_And_Return_Map_Metadata()
    {
        using var temp = new TempDiscoveryDirectory();

        var entry = new VisualMapEntryDto(new NodeRef(9, 2), "Button", "Save", new RectDto(1, 2, 30, 40));
        var gap = new CaptureGapDto(null, new RectDto(0, 0, 10, 10), CaptureGapReason.NativeSurface);
        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("screenshot", _ => new ScreenshotResult(
            "png", 10, 20, 1.5, new byte[] { 1, 2, 3 }, 9, new[] { entry }, new[] { gap }));
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InspectionTools(session);

        var blocks = (await tools.Screenshot(includeNodeMap: true)).ToArray();

        Assert.True(agent.LastParams("screenshot")!.Value.GetProperty("includeNodeMap").GetBoolean());
        var metadata = Assert.IsType<TextContentBlock>(blocks[1]);
        using var metadataJson = JsonDocument.Parse(metadata.Text);
        Assert.Equal(9, metadataJson.RootElement.GetProperty("snapshotId").GetInt64());
        Assert.Equal("Button", metadataJson.RootElement.GetProperty("nodeMap")[0].GetProperty("type").GetString());
        Assert.Equal("nativeSurface", metadataJson.RootElement.GetProperty("gaps")[0].GetProperty("reason").GetString());
    }

    private static TargetDto Target(long snapshotId, int nodeId)
        => new() { SnapshotId = snapshotId, NodeId = nodeId };

    [Fact]
    public async Task A_Typed_Agent_Error_On_A_Binary_Tool_Should_Surface_As_McpException()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        agent.Handle("screenshot", _ =>
            throw new InspectorRpcException(InspectorErrorCode.TooLarge, "Encoded PNG exceeds maxBytes."));
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InspectionTools(session);

        var typedError = await Assert.ThrowsAsync<McpException>(() => tools.Screenshot());
        Assert.StartsWith("too-large:", typedError.Message);

        agent.Handle("screenshot", _ => new { Format = "png", PixelWidth = 1, PixelHeight = 1, Scaling = 1.0, Data = 123 });
        var malformed = await Assert.ThrowsAsync<McpException>(() => tools.Screenshot());
        Assert.Contains("malformed agent result", malformed.Message);
        Assert.Contains("ScreenshotResult", malformed.Message);
    }

    [Fact]
    public async Task A_Screenshot_Result_Missing_Data_Should_Report_Malformed_Result()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        // No "data" property at all - InspectorJson's options let the positional record
        // constructor silently bind ScreenshotResult.Data to null instead of throwing, so
        // the malformed-shape guard must be an explicit non-null check, not just a
        // catch(JsonException).
        agent.Handle("screenshot", _ => new { Format = "png", PixelWidth = 1, PixelHeight = 1, Scaling = 1.0 });
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InspectionTools(session);

        var exception = await Assert.ThrowsAsync<McpException>(() => tools.Screenshot());

        Assert.Equal("internal error: malformed agent result (ScreenshotResult)", exception.Message);
    }

    [Fact]
    public async Task An_OpenAsset_Result_Missing_Data_Should_Report_Malformed_Result()
    {
        using var temp = new TempDiscoveryDirectory();

        await using var agent = new FakeAgent(McpTestSupport.SampleCapabilities());
        // No "data" property - same silent-null shape as the screenshot case above, this
        // time on OpenAssetResult. The malformed guard is Data-only now: a missing/null
        // "contentType" alone is NOT malformed - it takes the base64-fallback path covered by
        // OpenAsset_With_A_Null_ContentType_Should_Fall_Back_To_Base64.
        agent.Handle("openAsset", _ => new { Uri = "avares://x/icon.png", Length = 0 });
        agent.Start();
        McpTestSupport.WriteInstance(temp.Path, agent.Instance);

        await using var session = new AgentSession(temp.Path);
        await session.AttachAsync(agent.Instance.Pid);
        var tools = new InspectionTools(session);

        var exception = await Assert.ThrowsAsync<McpException>(
            () => tools.OpenAsset("avares://x/icon.png"));

        Assert.Equal("internal error: malformed agent result (OpenAssetResult)", exception.Message);
    }

    private static IEnumerable<string> ToolNames()
        => ToolMethods().Select(m => m.GetCustomAttribute<McpServerToolAttribute>()!.Name!);

    private static Dictionary<string, string> ToolDescriptions()
        => ToolMethods().ToDictionary(
            m => m.GetCustomAttribute<McpServerToolAttribute>()!.Name!,
            m => m.GetCustomAttribute<DescriptionAttribute>()!.Description);

    private static string ParameterDescription(Type type, string methodName, string parameterName)
        => type.GetMethod(methodName)!
            .GetParameters()
            .Single(parameter => parameter.Name == parameterName)
            .GetCustomAttribute<DescriptionAttribute>()!
            .Description;

    private static IEnumerable<MethodInfo> ToolMethods()
        => new[] { typeof(AppTools), typeof(InspectionTools), typeof(InteractionTools) }
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            .Where(m => m.GetCustomAttribute<McpServerToolAttribute>() is not null);
}
