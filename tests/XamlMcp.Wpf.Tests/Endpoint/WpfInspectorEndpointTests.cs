using System.Runtime.Versioning;
using System.Reflection;
using System.Text.Json;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf;
using XamlMcp.Wpf.Dispatch;
using Xunit;

namespace XamlMcp.Wpf.Tests.Endpoint;

public sealed class WpfInspectorEndpointTests
{
    [Fact]
    public async Task Initial_Capabilities_Should_Identify_Wpf_And_Keep_All_UI_Routes_Disabled()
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
        Assert.All(capabilities.Tools, capability => Assert.False(capability.Value));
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
            new JsonRpcRequest { Method = "getTree" }, CancellationToken.None));

        Assert.Equal(InspectorErrorCode.UnsupportedCapability, exception.Code);
        Assert.Contains("tree", exception.Message, StringComparison.Ordinal);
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
}
