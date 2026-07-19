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
        "getTree", "search", "getAncestors", "getProps", "setProp", "getStyles",
        "getResources", "screenshot", "pseudoClass", "input", "invokeAction",
        "getAssets", "openAsset",
    ];

    [Fact]
    public void BuildCapabilities_Should_Describe_The_Initial_Protocol_V1_Boundary()
    {
        var capabilities = new WinUiInspectorEndpoint().BuildCapabilities();

        Assert.Equal("XamlMcp.WinUI", capabilities.Product);
        Assert.Equal("winui", capabilities.FrameworkId);
        Assert.Equal(ProtocolInfo.ProtocolVersion, capabilities.ProtocolVersion);
        Assert.Equal(18, capabilities.Tools.Count);
        Assert.All(capabilities.Tools, pair => Assert.False(pair.Value, pair.Key));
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

    public static IEnumerable<object[]> DisabledMethodData()
        => DisabledMethods.Select(method => new object[] { method });
}
