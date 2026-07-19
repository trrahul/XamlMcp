using System.Runtime.Versioning;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf;
using XamlMcp.Wpf.Dispatch;
using XamlMcp.Wpf.Nodes;
using Xunit;

namespace XamlMcp.Wpf.Tests.Endpoint;

public sealed class WpfInspectorEndpointTests
{
    [Fact]
    public async Task Tree_Slice_Capabilities_Should_Enable_Only_Tree_Search_And_Ancestors()
    {
        await using var fixture = new WpfStaFixture();
        var endpoint = new WpfInspectorEndpoint(new WpfDispatcher(fixture.Dispatcher));

        var capabilities = endpoint.BuildCapabilities();

        Assert.Equal("XamlMcp.Wpf", capabilities.Product);
        Assert.Equal("wpf", capabilities.FrameworkId);
        Assert.NotEmpty(capabilities.FrameworkVersion);
        Assert.Equal(1, capabilities.ProtocolVersion);
        Assert.Equal(ProtocolInfo.ProtocolVersion, capabilities.ProtocolVersion);
        Assert.Equal(
            ["action", "action.command", "ancestors", "assets", "input", "input-raw", "observe",
             "open-asset", "props", "pseudo-class", "resources", "screenshot", "search",
             "search.pseudoClass", "search.styleClass", "set-prop", "styles", "tree"],
            capabilities.Tools.Keys.OrderBy(key => key, StringComparer.Ordinal));
        Assert.True(capabilities.Tools["tree"]);
        Assert.True(capabilities.Tools["search"]);
        Assert.True(capabilities.Tools["ancestors"]);
        Assert.All(
            capabilities.Tools.Where(capability =>
                capability.Key is not "tree" and not "search" and not "ancestors"),
            capability => Assert.False(capability.Value));
    }

    [Fact]
    public async Task GetCapabilities_Should_Return_The_Same_Capability_Table()
    {
        await using var fixture = new WpfStaFixture();
        var endpoint = new WpfInspectorEndpoint(new WpfDispatcher(fixture.Dispatcher));

        var result = Assert.IsType<CapabilitiesDto>(await endpoint.HandleAsync(
            new JsonRpcRequest { Method = "getCapabilities" }, CancellationToken.None));

        Assert.Equal(
            JsonSerializer.Serialize(endpoint.BuildCapabilities(), InspectorJson.Options),
            JsonSerializer.Serialize(result, InspectorJson.Options));
    }

    [Fact]
    public async Task A_Known_Disabled_Method_Should_Report_UnsupportedCapability()
    {
        await using var fixture = new WpfStaFixture();
        var endpoint = new WpfInspectorEndpoint(new WpfDispatcher(fixture.Dispatcher));

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => endpoint.HandleAsync(
            new JsonRpcRequest { Method = "getProps" }, CancellationToken.None));

        Assert.Equal(InspectorErrorCode.UnsupportedCapability, exception.Code);
        Assert.Contains("props", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_Unknown_Method_Should_Report_MethodNotFound()
    {
        await using var fixture = new WpfStaFixture();
        var endpoint = new WpfInspectorEndpoint(new WpfDispatcher(fixture.Dispatcher));

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => endpoint.HandleAsync(
            new JsonRpcRequest { Method = "not-real" }, CancellationToken.None));

        Assert.Equal(InspectorErrorCode.MethodNotFound, exception.Code);
    }

    [Fact]
    public async Task Enabled_Tree_Routes_Should_Deserialize_And_Dispatch_Through_The_Endpoint()
    {
        await using var fixture = new WpfStaFixture();
        var root = await fixture.InvokeAsync(() =>
        {
            var panel = new StackPanel { Name = "panel" };
            panel.Children.Add(new Button { Name = "ok", Content = "Hello" });
            return panel;
        });
        var endpoint = new WpfInspectorEndpoint(
            new WpfDispatcher(fixture.Dispatcher),
            new StaticRoots(root));

        var tree = Assert.IsType<TreeResult>(await endpoint.HandleAsync(
            Request("getTree", new TreeRequest()), CancellationToken.None));
        var button = tree.Roots[0].Children!.Single();

        var ancestors = Assert.IsType<AncestorsResult>(await endpoint.HandleAsync(
            Request("getAncestors", new NodeRef(tree.SnapshotId, button.NodeId)),
            CancellationToken.None));
        Assert.Equal("panel", ancestors.Ancestors[0].Name);

        var search = Assert.IsType<SearchResult>(await endpoint.HandleAsync(
            Request("search", new SearchRequest { Name = "ok" }), CancellationToken.None));
        Assert.Single(search.Matches);
    }

    [Fact]
    public void Package_Should_Target_Net8_Windows()
    {
        var assembly = typeof(WpfInspectorEndpoint).Assembly;
        var framework = assembly.GetCustomAttribute<TargetFrameworkAttribute>();
        var platform = assembly.GetCustomAttributes(typeof(TargetPlatformAttribute), inherit: false)
            .Cast<TargetPlatformAttribute>()
            .Single();

        Assert.Equal(".NETCoreApp,Version=v8.0", framework!.FrameworkName);
        Assert.StartsWith("Windows", platform.PlatformName, StringComparison.OrdinalIgnoreCase);
    }

    private static JsonRpcRequest Request(string method, object parameters)
        => new()
        {
            Method = method,
            Params = JsonSerializer.SerializeToElement(parameters, InspectorJson.Options),
        };

    private sealed class StaticRoots(params DependencyObject[] roots) : IWpfRootsProvider
    {
        public IReadOnlyList<DependencyObject> GetRoots() => roots;
    }
}
