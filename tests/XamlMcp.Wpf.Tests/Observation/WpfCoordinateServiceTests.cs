using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Text.Json;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Dispatch;
using XamlMcp.Wpf.Nodes;
using XamlMcp.Wpf.Observation;
using Xunit;

namespace XamlMcp.Wpf.Tests.Observation;

public sealed class WpfCoordinateServiceTests
{
    [Fact]
    public async Task HitTest_Should_Return_Deepest_First_Through_The_Locator_Root_In_One_Snapshot()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var leaf = new Border { Name = "leaf", Background = Brushes.Red };
            var scope = new Border { Name = "scope", Background = Brushes.Blue, Child = leaf };
            Layout(scope, 100, 80);
            var roots = new Roots(scope);
            var nodes = new WpfNodeRegistry();
            var initialSnapshotId = nodes.CurrentSnapshotId;
            var before = WpfTreeFingerprint.Capture([scope]);

            var result = new WpfCoordinateService(nodes, roots).HitTest(new HitTestRequest
            {
                Root = new TargetDto { Name = "scope" },
                X = 5,
                Y = 5,
            });

            Assert.Equal(initialSnapshotId + 1, result.SnapshotId);
            Assert.Equal("leaf", result.Entries[0].Name);
            Assert.Equal("scope", result.Entries[^1].Name);
            Assert.All(result.Entries,
                entry => Assert.Equal(result.SnapshotId, entry.Reference.SnapshotId));
            AssertUnchanged(before, WpfTreeFingerprint.Capture([scope]));
            return true;
        });
    }

    [Fact]
    public async Task HitTest_Should_Return_An_Empty_Fresh_Snapshot_Outside_The_Root()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var root = new Border { Background = Brushes.Red };
            Layout(root, 40, 30);
            var roots = new Roots(root);
            var nodes = new WpfNodeRegistry();
            var initialSnapshotId = nodes.CurrentSnapshotId;
            var result = new WpfCoordinateService(nodes, roots)
                .HitTest(new HitTestRequest { X = 100, Y = 100 });

            Assert.Empty(result.Entries);
            Assert.Equal(initialSnapshotId + 1, result.SnapshotId);
            return true;
        });
    }

    [Fact]
    public async Task HitTest_Should_Reject_Ambiguous_Implicit_Roots_With_Bounded_Candidates()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var roots = new Roots(new Border { Name = "first" }, new Border { Name = "second" });
            var nodes = new WpfNodeRegistry();
            var initialSnapshotId = nodes.CurrentSnapshotId;
            var exception = Assert.Throws<InspectorRpcException>(() =>
                new WpfCoordinateService(nodes, roots)
                    .HitTest(new HitTestRequest { X = 1, Y = 1 }));

            Assert.Equal(InspectorErrorCode.AmbiguousTarget, exception.Code);
            Assert.Equal(2, Assert.IsType<AmbiguousTargetDetails>(exception.Details).Candidates.Count);
            Assert.Equal(initialSnapshotId + 1, nodes.CurrentSnapshotId);
            return true;
        });
    }

    [Theory]
    [InlineData(double.NaN, 0)]
    [InlineData(0, double.NegativeInfinity)]
    public async Task HitTest_Should_Reject_Nonfinite_Coordinates_Without_A_Snapshot(double x, double y)
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var roots = new Roots(new Border());
            var nodes = new WpfNodeRegistry();
            var initialSnapshotId = nodes.CurrentSnapshotId;
            var exception = Assert.Throws<InspectorRpcException>(() =>
                new WpfCoordinateService(nodes, roots)
                    .HitTest(new HitTestRequest { X = x, Y = y }));

            Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
            Assert.Equal(initialSnapshotId, nodes.CurrentSnapshotId);
            return true;
        });
    }

    [Fact]
    public async Task Wpf_Endpoint_Should_Advertise_And_Route_HitTest()
    {
        await using var fixture = new WpfStaFixture();
        var root = await fixture.InvokeAsync(() =>
        {
            var value = new Border { Background = Brushes.Red };
            Layout(value, 40, 30);
            return value;
        });
        var endpoint = new WpfInspectorEndpoint(
            new WpfDispatcher(fixture.Dispatcher),
            new Roots(root));

        Assert.True(endpoint.BuildCapabilities().Tools["hit-test"]);
        var result = Assert.IsType<XamlMcp.Protocol.HitTestResult>(await endpoint.HandleAsync(
            Request(ProtocolMethods.HitTest, new HitTestRequest { X = 5, Y = 5 }),
            CancellationToken.None));
        Assert.NotEmpty(result.Entries);
    }

    private static JsonRpcRequest Request<T>(string method, T value)
        => new()
        {
            Method = method,
            Params = JsonSerializer.SerializeToElement(value, InspectorJson.Options),
        };

    private static void Layout(FrameworkElement root, double width, double height)
    {
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        root.UpdateLayout();
    }

    private static void AssertUnchanged(WpfTreeFingerprint before, WpfTreeFingerprint after)
    {
        var digest = WpfChangeDiff.Diff(before, after, [], 0, null, 0);
        Assert.Empty(digest.NodesAdded);
        Assert.Empty(digest.NodesRemoved);
        Assert.Empty(digest.PropertyChanges);
        Assert.Empty(digest.TopLevelChanges);
    }

    private sealed class Roots(params DependencyObject[] roots) : IWpfRootsProvider
    {
        public IReadOnlyList<DependencyObject> GetRoots() => roots;
    }
}
