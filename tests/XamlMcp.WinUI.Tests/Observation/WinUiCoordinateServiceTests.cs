using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.Text.Json;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Dispatch;
using XamlMcp.WinUI.Nodes;
using XamlMcp.WinUI.Observation;
using XamlMcp.WinUI.Windows;
using Xunit;

namespace XamlMcp.WinUI.Tests.Observation;

public sealed class WinUiCoordinateServiceTests
{
    [Fact]
    public async Task HitTest_Should_Order_Containing_Bounds_Deepest_First_In_One_Unchanged_Snapshot()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var host = Assert.IsType<Grid>(window.Content);
            var leaf = new Border { Name = "coordinateLeaf", Background = new SolidColorBrush(Microsoft.UI.Colors.Red) };
            var container = new Grid { Name = "coordinateContainer", Children = { leaf } };
            var scope = new Border
            {
                Name = "coordinateScope",
                Width = 100,
                Height = 80,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Child = container,
            };
            host.Children.Add(scope);
            try
            {
                host.UpdateLayout();
                var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
                var initialSnapshotId = nodes.CurrentSnapshotId;
                var service = new WinUiCoordinateService(nodes, () => [scope]);
                var before = WinUiTreeFingerprint.Capture([scope]);

                var result = service.HitTest(new HitTestRequest
                {
                    Root = new TargetDto { Name = "coordinateScope" },
                    X = 5,
                    Y = 5,
                });

                Assert.Equal(initialSnapshotId + 1, result.SnapshotId);
                Assert.Equal("coordinateLeaf", result.Entries[0].Name);
                Assert.Equal("coordinateScope", result.Entries[^1].Name);
                Assert.All(result.Entries,
                    entry => Assert.Equal(result.SnapshotId, entry.Reference.SnapshotId));
                AssertUnchanged(before, WinUiTreeFingerprint.Capture([scope]));
            }
            finally
            {
                host.Children.Remove(scope);
            }
            return true;
        });
    }

    [Fact]
    public async Task HitTest_Should_Return_An_Empty_Fresh_Snapshot_Outside_The_Root()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var host = Assert.IsType<Grid>(window.Content);
            var scope = new Border { Width = 40, Height = 30 };
            host.Children.Add(scope);
            try
            {
                host.UpdateLayout();
                var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
                var initialSnapshotId = nodes.CurrentSnapshotId;
                var result = new WinUiCoordinateService(nodes, () => [scope])
                    .HitTest(new HitTestRequest { X = 100, Y = 100 });

                Assert.Empty(result.Entries);
                Assert.Equal(initialSnapshotId + 1, result.SnapshotId);
            }
            finally
            {
                host.Children.Remove(scope);
            }
            return true;
        });
    }

    [Fact]
    public async Task HitTest_Should_Prune_Children_Of_A_Collapsed_Ancestor()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var host = Assert.IsType<Grid>(window.Content);
            var hidden = new Grid
            {
                Visibility = Visibility.Collapsed,
                Width = 100,
                Height = 80,
            };
            for (var index = 0; index < 10_001; index++)
            {
                hidden.Children.Add(new Border { Width = 20, Height = 20 });
            }
            var scope = new Grid
            {
                Width = 100,
                Height = 80,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Children = { hidden },
            };
            host.Children.Add(scope);
            try
            {
                host.UpdateLayout();
                var result = new WinUiCoordinateService(
                        new WinUiNodeRegistry(window.DispatcherQueue),
                        () => [scope])
                    .HitTest(new HitTestRequest { X = 5, Y = 5 });

                Assert.Single(result.Entries);
            }
            finally
            {
                host.Children.Remove(scope);
            }
            return true;
        });
    }

    [Fact]
    public async Task HitTest_Should_Reject_Ambiguous_Implicit_Roots_With_Bounded_Candidates()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var host = Assert.IsType<Grid>(window.Content);
            var first = new Border { Name = "coordinateFirst" };
            var second = new Border { Name = "coordinateSecond" };
            host.Children.Add(first);
            host.Children.Add(second);
            try
            {
                host.UpdateLayout();
                var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
                var initialSnapshotId = nodes.CurrentSnapshotId;
                var exception = Assert.Throws<InspectorRpcException>(() =>
                    new WinUiCoordinateService(nodes, () => [first, second])
                        .HitTest(new HitTestRequest { X = 1, Y = 1 }));

                Assert.Equal(InspectorErrorCode.AmbiguousTarget, exception.Code);
                Assert.Equal(2, Assert.IsType<AmbiguousTargetDetails>(exception.Details).Candidates.Count);
                Assert.Equal(initialSnapshotId + 1, nodes.CurrentSnapshotId);
            }
            finally
            {
                host.Children.Remove(first);
                host.Children.Remove(second);
            }
            return true;
        });
    }

    [Theory]
    [InlineData(double.NaN, 0)]
    [InlineData(0, double.PositiveInfinity)]
    public async Task HitTest_Should_Reject_Nonfinite_Coordinates_Without_A_Snapshot(double x, double y)
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
            var initialSnapshotId = nodes.CurrentSnapshotId;
            var exception = Assert.Throws<InspectorRpcException>(() =>
                new WinUiCoordinateService(nodes, () => [root])
                    .HitTest(new HitTestRequest { X = x, Y = y }));

            Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
            Assert.Equal(initialSnapshotId, nodes.CurrentSnapshotId);
            return true;
        });
    }

    [Fact]
    public async Task WinUi_Endpoint_Should_Advertise_And_Route_HitTest()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var windows = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = windows.Register(window);
            var endpoint = new WinUiInspectorEndpoint(
                new WinUiDispatcher(window.DispatcherQueue), windows);

            Assert.True(endpoint.BuildCapabilities().Tools["hit-test"]);
            var result = Assert.IsType<HitTestResult>(await endpoint.HandleAsync(
                Request(ProtocolMethods.HitTest, new HitTestRequest { X = 5, Y = 5 }),
                CancellationToken.None));
            Assert.NotEmpty(result.Entries);
            return true;
        });
    }

    private static JsonRpcRequest Request<T>(string method, T value)
        => new()
        {
            Method = method,
            Params = JsonSerializer.SerializeToElement(value, InspectorJson.Options),
        };

    private static void AssertUnchanged(WinUiTreeFingerprint before, WinUiTreeFingerprint after)
    {
        var digest = WinUiChangeDiff.Diff(before, after, [], 0, null, 0);
        Assert.Empty(digest.NodesAdded);
        Assert.Empty(digest.NodesRemoved);
        Assert.Empty(digest.PropertyChanges);
        Assert.Empty(digest.TopLevelChanges);
    }
}
