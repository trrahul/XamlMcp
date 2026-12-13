using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Dispatch;
using XamlMcp.WinUI.Windows;
using Xunit;

namespace XamlMcp.WinUI.Tests.Endpoint;

public sealed class WinUiInspectorEndpointTests
{
    private static readonly string[] DisabledMethods =
    [
        "getTree", "search", "getAncestors", "getProps", "setProp", "getStyles", "getBindings",
        "getResources", "screenshot", "waitFor", "hitTest", "pseudoClass", "getPseudoClasses", "input", "invokeAction",
        "getAssets", "openAsset", "getFailures",
    ];

    [Fact]
    public void BuildCapabilities_Should_Describe_The_Protocol_V2_Boundary()
    {
        var winUiCapabilities = new WinUiInspectorEndpoint().BuildCapabilities();

        Assert.Equal("XamlMcp.WinUI", winUiCapabilities.Product);
        Assert.Equal("winui", winUiCapabilities.FrameworkId);
        Assert.Equal(ProtocolInfo.ProtocolVersion, winUiCapabilities.ProtocolVersion);
        Assert.Equal(28, winUiCapabilities.Tools.Count);
        Assert.All(winUiCapabilities.Tools, pair => Assert.False(pair.Value, pair.Key));
        Assert.False(winUiCapabilities.Tools["input-routed"]);
    }

    [Theory]
    [MemberData(nameof(DisabledMethodData))]
    public async Task HandleAsync_Should_Reject_Disabled_Methods_Before_Service_Lookup(string method)
    {
        var endpoint = new WinUiInspectorEndpoint();

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => endpoint.HandleAsync(
            new JsonRpcRequest { Method = method },
            CancellationToken.None));

        Assert.Equal(InspectorErrorCode.UnsupportedCapability, exception.Code);
    }

    [Fact]
    public async Task HandleAsync_Should_Return_Capabilities_Without_A_Dispatch()
    {
        var endpoint = new WinUiInspectorEndpoint();

        var result = await endpoint.HandleAsync(
            new JsonRpcRequest { Method = "getCapabilities" },
            CancellationToken.None);

        var expected = endpoint.BuildCapabilities();
        var actual = Assert.IsType<CapabilitiesDto>(result);
        Assert.Equal(expected with { Tools = actual.Tools }, actual);
        Assert.Equal(expected.Tools.OrderBy(pair => pair.Key), actual.Tools.OrderBy(pair => pair.Key));
    }

    [Fact]
    public async Task HandleAsync_Should_Reject_Unknown_Methods()
    {
        var endpoint = new WinUiInspectorEndpoint();

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => endpoint.HandleAsync(
            new JsonRpcRequest { Method = "futureMethod" },
            CancellationToken.None));

        Assert.Equal(InspectorErrorCode.MethodNotFound, exception.Code);
    }

    [Fact]
    public async Task Composed_Endpoint_Should_Advertise_And_Route_Visual_Tree_Methods()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var windows = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = windows.Register(window);
            var endpoint = new WinUiInspectorEndpoint(
                new WinUiDispatcher(window.DispatcherQueue),
                windows);

            var capabilities = endpoint.BuildCapabilities();
            Assert.True(capabilities.Tools["tree"]);
            Assert.True(capabilities.Tools["search"]);
            Assert.True(capabilities.Tools["ancestors"]);
            Assert.True(capabilities.Tools["props"]);
            Assert.True(capabilities.Tools["set-prop"]);
            Assert.True(capabilities.Tools["styles"]);
            Assert.False(capabilities.Tools["bindings"]);
            Assert.False(capabilities.Tools["failures"]);
            Assert.True(capabilities.Tools["resources"]);
            Assert.True(capabilities.Tools["screenshot"]);
            Assert.False(capabilities.Tools["screenshot.nodeMap"]);
            Assert.False(capabilities.Tools["wait-for"]);
            Assert.True(capabilities.Tools["hit-test"]);
            Assert.True(capabilities.Tools["action"]);
            Assert.True(capabilities.Tools["action.command"]);
            Assert.True(capabilities.Tools["assets"]);
            Assert.True(capabilities.Tools["open-asset"]);
            Assert.True(capabilities.Tools["observe"]);
            Assert.True(capabilities.Tools["input"]);
            Assert.True(capabilities.Tools["input-raw"]);
            Assert.False(capabilities.Tools["input-routed"]);
            Assert.False(capabilities.Tools["tree.logical"]);
            Assert.False(capabilities.Tools["props.complete"]);
            Assert.False(capabilities.Tools["props.sourceLocation"]);
            Assert.False(capabilities.Tools["search.styleClass"]);

            var result = await endpoint.HandleAsync(
                new JsonRpcRequest
                {
                    Method = "getTree",
                    Params = System.Text.Json.JsonSerializer.SerializeToElement(
                        new TreeRequest(),
                        InspectorJson.Options),
                },
                CancellationToken.None);
            Assert.NotEmpty(Assert.IsType<TreeResult>(result).Roots);
            return true;
        });
    }

    [Fact]
    public async Task Composed_Endpoint_Should_Reject_Wait_And_Screenshot_Node_Map_As_Typed_Gaps()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var windows = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = windows.Register(window);
            var endpoint = new WinUiInspectorEndpoint(
                new WinUiDispatcher(window.DispatcherQueue),
                windows);

            var wait = await Assert.ThrowsAsync<InspectorRpcException>(() => endpoint.HandleAsync(
                Request("waitFor", new WaitForRequest
                {
                    Target = new TargetDto { Name = "missing" },
                    Condition = WaitCondition.Exists,
                }),
                CancellationToken.None));
            var nodeMap = await Assert.ThrowsAsync<InspectorRpcException>(() => endpoint.HandleAsync(
                Request("screenshot", new ScreenshotRequest { IncludeNodeMap = true }),
                CancellationToken.None));

            Assert.Equal(InspectorErrorCode.UnsupportedCapability, wait.Code);
            Assert.Equal(InspectorErrorCode.UnsupportedCapability, nodeMap.Code);
            return true;
        });
    }

    [Fact]
    public async Task Composed_Endpoint_Should_Route_Input_And_Keep_Routed_Injection_Unsupported()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var windows = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = windows.Register(window);
            var endpoint = new WinUiInspectorEndpoint(
                new WinUiDispatcher(window.DispatcherQueue),
                windows);

            var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => endpoint.HandleAsync(
                Request("input", new InputRequest
                {
                    Kind = "move",
                    Mechanism = "routed",
                    X = 1,
                    Y = 1,
                }),
                CancellationToken.None));

            Assert.Equal(InspectorErrorCode.UnsupportedCapability, exception.Code);
            return true;
        });
    }

    [Fact]
    public async Task Composed_Endpoint_Should_Translate_Undefined_Params_To_InvalidQuery()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var windows = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = windows.Register(window);
            var endpoint = new WinUiInspectorEndpoint(
                new WinUiDispatcher(window.DispatcherQueue),
                windows);

            var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => endpoint.HandleAsync(
                new JsonRpcRequest { Method = "getTree", Params = default(System.Text.Json.JsonElement) },
                CancellationToken.None));

            Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
            return true;
        });
    }

    [Fact]
    public async Task Composed_Endpoint_Should_Route_Value_Methods_Through_The_Tree_Snapshot()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var root = Assert.IsType<Microsoft.UI.Xaml.Controls.Grid>(window.Content);
            var button = new Microsoft.UI.Xaml.Controls.Button
            {
                Name = "endpointValueButton",
                Content = "endpoint",
                Height = 30,
            };
            root.Children.Add(button);
            root.UpdateLayout();
            var windows = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = windows.Register(window);
            try
            {
                var endpoint = new WinUiInspectorEndpoint(
                    new WinUiDispatcher(window.DispatcherQueue),
                    windows);
                var search = Assert.IsType<SearchResult>(await endpoint.HandleAsync(
                    Request("search", new SearchRequest { Name = "endpointValueButton" }),
                    CancellationToken.None));
                var match = Assert.Single(search.Matches);
                var nodeRef = new NodeRef(search.SnapshotId, match.NodeId);
                var locator = new TargetDto { Name = "endpointValueButton" };

                var props = Assert.IsType<PropsResult>(await endpoint.HandleAsync(
                    Request("getProps", new PropsRequest { Target = locator, Filter = "Width" }),
                    CancellationToken.None));
                Assert.Contains(props.Properties, row => row.Name == "Width");

                var set = Assert.IsType<SetPropResult>(await endpoint.HandleAsync(
                    Request("setProp", new SetPropRequest
                    {
                        Target = locator,
                        Name = "Width",
                        Value = new ValueDto(ValueKind.Number, "72", null, null, false),
                    }),
                    CancellationToken.None));
                Assert.Equal("72", set.EffectiveValue.Text);
                Assert.NotNull(set.Digest);

                var styles = Assert.IsType<StylesResult>(await endpoint.HandleAsync(
                    Request("getStyles", new TargetRequest { Target = Target(nodeRef) }), CancellationToken.None));
                Assert.True(styles.Degraded);
                var resources = Assert.IsType<ResourcesResult>(await endpoint.HandleAsync(
                    Request("getResources", new ResourcesRequest { Target = Target(nodeRef) }),
                    CancellationToken.None));
                Assert.NotNull(resources.Resources);

                var action = Assert.IsType<ActionResult>(await endpoint.HandleAsync(
                    Request("invokeAction", new ActionRequest { Target = Target(nodeRef), Pattern = "invoke" }),
                    CancellationToken.None));
                Assert.Equal("invoke", action.Pattern);
                Assert.NotNull(action.Digest);
                var screenshot = Assert.IsType<ScreenshotResult>(await endpoint.HandleAsync(
                    Request("screenshot", new ScreenshotRequest { Target = Target(nodeRef) }),
                    CancellationToken.None));
                Assert.Equal("png", screenshot.Format);
                var assets = Assert.IsType<AssetsResult>(await endpoint.HandleAsync(
                    new JsonRpcRequest { Method = "getAssets" }, CancellationToken.None));
                Assert.NotNull(assets.Assets);
                var nextTree = Assert.IsType<TreeResult>(await endpoint.HandleAsync(
                    Request("getTree", new TreeRequest()), CancellationToken.None));
                Assert.Equal(search.SnapshotId + 1, nextTree.SnapshotId);
            }
            finally
            {
                root.Children.Remove(button);
            }
            return true;
        });
    }

    private static JsonRpcRequest Request<T>(string method, T parameters)
        => new()
        {
            Method = method,
            Params = System.Text.Json.JsonSerializer.SerializeToElement(parameters, InspectorJson.Options),
        };

    private static TargetDto Target(NodeRef reference)
        => new() { SnapshotId = reference.SnapshotId, NodeId = reference.NodeId };

    public static IEnumerable<object[]> DisabledMethodData()
        => DisabledMethods.Select(method => new object[] { method });
}
