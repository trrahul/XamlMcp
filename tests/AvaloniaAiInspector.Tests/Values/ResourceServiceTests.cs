using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaAiInspector.Agent.Nodes;
using AvaloniaAiInspector.Agent.Values;
using AvaloniaAiInspector.Protocol;
using AvaloniaAiInspector.Protocol.JsonRpc;
using AvaloniaAiInspector.Tests.Compat;
using Xunit;

namespace AvaloniaAiInspector.Tests.Values;

public class ResourceServiceTests
{
    [Fact]
    public async Task GetResources_On_A_Control_Should_Report_A_Window_Resource_With_Window_DefinedIn()
    {
        var registry = new NodeRegistry();
        var service = new ResourceService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var window = new Window { Content = button };
            window.Resources["accent"] = new SolidColorBrush(Colors.Red);
            window.Show();

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);

            var resources = service.GetResources(
                new ResourcesRequest { Ref = new NodeRef(snapshotId, nodeId) });
            window.Close();
            return resources;
        });

        var accent = Assert.Single(result.Resources, r => r.Key == "accent");
        Assert.Equal("Window", accent.DefinedIn);
        Assert.Equal(ValueKind.Brush, accent.Value.Kind);
    }

    [Fact]
    public async Task GetResources_When_A_Control_Redefines_A_Window_Resource_Should_Report_The_Nearest_Definition()
    {
        var registry = new NodeRegistry();
        var service = new ResourceService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            button.Resources["accent"] = new SolidColorBrush(Colors.Blue);
            var window = new Window { Content = button };
            window.Resources["accent"] = new SolidColorBrush(Colors.Red);
            window.Show();

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);

            var resources = service.GetResources(
                new ResourcesRequest { Ref = new NodeRef(snapshotId, nodeId) });
            window.Close();
            return resources;
        });

        // Nearest-wins shadowing (§ Controller resolutions): the button's own definition must
        // win over the window's same-key entry - only one row for "accent", defined by Button.
        var accent = Assert.Single(result.Resources, r => r.Key == "accent");
        Assert.Equal(nameof(Button), accent.DefinedIn);
    }

    [Fact]
    public async Task GetResources_Should_Include_Keys_From_MergedDictionaries()
    {
        var registry = new NodeRegistry();
        var service = new ResourceService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var window = new Window { Content = button };
            window.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                ["merged-key"] = "merged-value",
            });
            window.Show();

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);

            var resources = service.GetResources(
                new ResourcesRequest { Ref = new NodeRef(snapshotId, nodeId) });
            window.Close();
            return resources;
        });

        var merged = Assert.Single(result.Resources, r => r.Key == "merged-key");
        Assert.Equal("Window", merged.DefinedIn);
        Assert.Equal("merged-value", merged.Value.Text);
    }

    [Fact]
    public async Task GetResources_Should_Cap_At_MaxResources_And_Report_Truncated()
    {
        var registry = new NodeRegistry();
        var service = new ResourceService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var window = new Window { Content = button };
            for (var i = 0; i < 5; i++)
            {
                window.Resources[$"key{i}"] = i;
            }

            window.Show();

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);

            var resources = service.GetResources(new ResourcesRequest
            {
                Ref = new NodeRef(snapshotId, nodeId),
                MaxResources = 2,
            });
            window.Close();
            return resources;
        });

        Assert.True(result.Truncated);
        Assert.Equal(2, result.Resources.Count);
    }

    [Fact]
    public async Task GetResources_With_Nonpositive_MaxResources_Should_Throw_InvalidQuery()
    {
        var registry = new NodeRegistry();
        var service = new ResourceService(registry);

        var nodeRef = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);
            return new NodeRef(snapshotId, nodeId);
        });

        var ex = await Assert.ThrowsAsync<InspectorRpcException>(() => HeadlessFixture.Dispatch(() =>
            service.GetResources(new ResourcesRequest { Ref = nodeRef, MaxResources = 0 })));

        Assert.Equal(InspectorErrorCode.InvalidQuery, ex.Code);
    }

    [Fact]
    public async Task GetResources_With_A_Stale_Ref_Should_Throw_StaleSnapshot()
    {
        var registry = new NodeRegistry();
        var service = new ResourceService(registry);

        var staleRef = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);
            return new NodeRef(snapshotId, nodeId);
        });

        // A second BeginSnapshot (as a fresh getTree call would trigger) invalidates staleRef.
        await HeadlessFixture.Dispatch(() => registry.BeginSnapshot());

        var ex = await Assert.ThrowsAsync<InspectorRpcException>(() => HeadlessFixture.Dispatch(() =>
            service.GetResources(new ResourcesRequest { Ref = staleRef })));

        Assert.Equal(InspectorErrorCode.StaleSnapshot, ex.Code);
    }

    [Fact]
    public async Task GetResources_With_Null_Ref_Should_Return_Application_Scope_Without_Throwing()
    {
        var registry = new NodeRegistry();
        var service = new ResourceService(registry);

        // App resources are process-global in the shared headless session, so this asserts
        // shape only - not exact contents (design brief, Task 5 steps).
        var result = await HeadlessFixture.Dispatch(
            () => service.GetResources(new ResourcesRequest { Ref = null }));

        Assert.NotNull(result.Resources);
        Assert.All(result.Resources, r => Assert.Equal("Application", r.DefinedIn));
    }
}
