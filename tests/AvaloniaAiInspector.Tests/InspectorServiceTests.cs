using System.Text.Json;
using Avalonia.Controls;
using AvaloniaAiInspector.Agent;
using AvaloniaAiInspector.Agent.Compat;
using AvaloniaAiInspector.Agent.Dispatch;
using AvaloniaAiInspector.Agent.Nodes;
using AvaloniaAiInspector.Protocol;
using AvaloniaAiInspector.Protocol.JsonRpc;
using AvaloniaAiInspector.Tests.Compat;
using AvaloniaAiInspector.Tests.Nodes;
using Xunit;

namespace AvaloniaAiInspector.Tests;

public class InspectorServiceTests
{
    private static JsonRpcRequest Request(string method, object? @params = null)
        => new()
        {
            Method = method,
            Id = JsonSerializer.SerializeToElement(1),
            Params = @params is null
                ? null
                : JsonSerializer.SerializeToElement(@params, InspectorJson.Options),
        };

    private static InspectorService CreateService(IRootsProvider roots)
        => new(
            AvaloniaCompat.Create(),
            new TreeService(new NodeRegistry(), roots),
            new UiDispatcher());

    [Fact]
    public async Task GetTree_Should_Round_Trip_A_TreeResult()
    {
        var (service, cleanup) = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Content = new Button { Name = "ok" } };
            window.Show();
            return (CreateService(new ListRootsProvider(window)), (Action)window.Close);
        });

        var result = await HeadlessFixture.Dispatch(
            async () => await service.HandleAsync(Request("getTree", new { }), CancellationToken.None));

        var tree = Assert.IsType<TreeResult>(result);
        Assert.True(tree.SnapshotId >= 1);
        Assert.Single(tree.Roots);
        await HeadlessFixture.Dispatch(() => { cleanup(); return 0; });
    }

    [Fact]
    public async Task An_Unknown_Method_Should_Error_Method_Not_Found()
    {
        var service = await HeadlessFixture.Dispatch(
            () => CreateService(new ListRootsProvider()));

        var ex = await Assert.ThrowsAsync<InspectorRpcException>(
            () => service.HandleAsync(Request("teleport"), CancellationToken.None));

        Assert.Equal(InspectorErrorCode.MethodNotFound, ex.Code);
        Assert.Contains("teleport", ex.Message);
    }

    [Fact]
    public async Task GetCapabilities_Should_Report_Implemented_Tools_And_Shim_Flags()
    {
        var service = await HeadlessFixture.Dispatch(
            () => CreateService(new ListRootsProvider()));

        var result = await service.HandleAsync(Request("getCapabilities"), CancellationToken.None);

        var capabilities = Assert.IsType<CapabilitiesDto>(result);
        Assert.Equal("AvaloniaAiInspector", capabilities.Product);
        Assert.True(capabilities.Tools["tree"]);
        Assert.True(capabilities.Tools["search"]);
        Assert.True(capabilities.Tools["ancestors"]);
        Assert.True(capabilities.Tools.ContainsKey("styles"));
        Assert.True(capabilities.Tools.ContainsKey("input-raw"));
        Assert.NotEmpty(capabilities.AvaloniaVersion);
    }

    [Fact]
    public async Task GetAncestors_With_A_Stale_Ref_Should_Surface_Stale_Snapshot()
    {
        var service = await HeadlessFixture.Dispatch(
            () => CreateService(new ListRootsProvider()));

        // Snapshot 0 is never current (BeginSnapshot starts at 1), so a default ref is stale.
        var ex = await Assert.ThrowsAsync<InspectorRpcException>(
            () => service.HandleAsync(
                Request("getAncestors", new { snapshotId = 0, nodeId = 0 }), CancellationToken.None));

        Assert.Equal(InspectorErrorCode.StaleSnapshot, ex.Code);
    }
}
