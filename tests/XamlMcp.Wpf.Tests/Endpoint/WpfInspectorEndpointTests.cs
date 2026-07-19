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
    public async Task Value_Slice_Capabilities_Should_Enable_Tree_And_Value_Routes()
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
        Assert.True(capabilities.Tools["props"]);
        Assert.True(capabilities.Tools["set-prop"]);
        Assert.True(capabilities.Tools["styles"]);
        Assert.True(capabilities.Tools["resources"]);
        Assert.All(
            capabilities.Tools.Where(capability =>
                capability.Key is not "tree" and not "search" and not "ancestors"
                    and not "props" and not "set-prop" and not "styles" and not "resources"),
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
            new JsonRpcRequest { Method = "screenshot" }, CancellationToken.None));

        Assert.Equal(InspectorErrorCode.UnsupportedCapability, exception.Code);
        Assert.Contains("screenshot", exception.Message, StringComparison.Ordinal);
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
    public async Task Enabled_Value_Routes_Should_Read_And_Write_Through_The_Endpoint()
    {
        await using var fixture = new WpfStaFixture();
        var root = await fixture.InvokeAsync(() =>
        {
            var button = new Button { Name = "target", Width = 20 };
            button.Resources["accent"] = "blue";
            return button;
        });
        var endpoint = new WpfInspectorEndpoint(
            new WpfDispatcher(fixture.Dispatcher),
            new StaticRoots(root));
        var tree = Assert.IsType<TreeResult>(await endpoint.HandleAsync(
            Request("getTree", new TreeRequest()), CancellationToken.None));
        var nodeRef = new NodeRef(tree.SnapshotId, tree.Roots[0].NodeId);

        var props = Assert.IsType<PropsResult>(await endpoint.HandleAsync(
            Request("getProps", new PropsRequest { Ref = nodeRef, Filter = "Width" }),
            CancellationToken.None));
        Assert.Contains(props.Properties, property => property.Name == "Width");

        var set = Assert.IsType<SetPropResult>(await endpoint.HandleAsync(
            Request("setProp", new SetPropRequest
            {
                Ref = nodeRef,
                Name = "Width",
                Value = new ValueDto(ValueKind.Number, "40", null, null, false),
            }),
            CancellationToken.None));
        Assert.Equal("40", set.EffectiveValue.Text);

        Assert.IsType<StylesResult>(await endpoint.HandleAsync(
            Request("getStyles", nodeRef), CancellationToken.None));
        var resources = Assert.IsType<ResourcesResult>(await endpoint.HandleAsync(
            Request("getResources", new ResourcesRequest { Ref = nodeRef }),
            CancellationToken.None));
        Assert.Contains(resources.Resources, resource => resource.Key == "accent");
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
