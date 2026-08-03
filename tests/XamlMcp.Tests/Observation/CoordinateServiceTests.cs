using Avalonia.Controls;
using Avalonia.Media;
using System.Text.Json;
using XamlMcp.Avalonia;
using XamlMcp.Avalonia.Compat;
using XamlMcp.Avalonia.Dispatch;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Observation;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Tests.Compat;
using XamlMcp.Tests.Nodes;
using Xunit;

namespace XamlMcp.Tests.Observation;

public sealed class CoordinateServiceTests
{
    [Fact]
    public async Task HitTest_Should_Return_Deepest_First_Through_The_Locator_Root_In_One_Snapshot()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var leaf = new Border { Name = "leaf", Background = Brushes.Red };
            var scope = new Border { Name = "scope", Background = Brushes.Blue, Child = leaf };
            var window = new Window { Width = 100, Height = 80, Content = scope };
            window.Show();
            try
            {
                global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                global::Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                var roots = new ListRootsProvider(window);
                var nodes = new NodeRegistry();
                var initialSnapshotId = nodes.CurrentSnapshotId;
                var service = new CoordinateService(nodes, roots);
                var before = TreeFingerprint.Capture([window]);

                var result = service.HitTest(new HitTestRequest
                {
                    Root = new TargetDto { Name = "scope" },
                    X = 5,
                    Y = 5,
                });

                Assert.Equal(initialSnapshotId + 1, result.SnapshotId);
                Assert.Equal(result.SnapshotId, nodes.CurrentSnapshotId);
                Assert.Equal("leaf", result.Entries[0].Name);
                Assert.Equal("scope", result.Entries[^1].Name);
                Assert.All(result.Entries,
                    entry => Assert.Equal(result.SnapshotId, entry.Reference.SnapshotId));
                AssertUnchanged(before, TreeFingerprint.Capture([window]));
            }
            finally
            {
                window.Close();
            }
            return true;
        });
    }

    [Fact]
    public async Task HitTest_Should_Return_An_Empty_Fresh_Snapshot_Outside_The_Root()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Width = 40, Height = 30, Content = new Border() };
            window.Show();
            try
            {
                var roots = new ListRootsProvider(window);
                var nodes = new NodeRegistry();
                var initialSnapshotId = nodes.CurrentSnapshotId;
                var result = new CoordinateService(nodes, roots)
                    .HitTest(new HitTestRequest { X = 100, Y = 100 });

                Assert.Empty(result.Entries);
                Assert.Equal(initialSnapshotId + 1, result.SnapshotId);
            }
            finally
            {
                window.Close();
            }
            return true;
        });
    }

    [Fact]
    public async Task HitTest_Should_Include_A_Disabled_Leaf()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var leaf = new Border
            {
                Name = "disabled-leaf",
                Background = Brushes.Red,
                IsEnabled = false,
            };
            var window = new Window { Width = 40, Height = 30, Content = leaf };
            window.Show();
            try
            {
                global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                global::Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();

                var result = new CoordinateService(
                    new NodeRegistry(),
                    new ListRootsProvider(window))
                    .HitTest(new HitTestRequest { X = 5, Y = 5 });

                Assert.Equal("disabled-leaf", result.Entries[0].Name);
            }
            finally
            {
                window.Close();
            }
            return true;
        });
    }

    [Fact]
    public async Task HitTest_Should_Reject_Ambiguous_Implicit_Roots_With_Bounded_Candidates()
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var roots = new ListRootsProvider(new Window { Name = "first" }, new Window { Name = "second" });
            var nodes = new NodeRegistry();
            var initialSnapshotId = nodes.CurrentSnapshotId;
            var exception = Assert.Throws<InspectorRpcException>(() =>
                new CoordinateService(nodes, roots)
                    .HitTest(new HitTestRequest { X = 1, Y = 1 }));

            Assert.Equal(InspectorErrorCode.AmbiguousTarget, exception.Code);
            var details = Assert.IsType<AmbiguousTargetDetails>(exception.Details);
            Assert.Equal(2, details.TotalMatches);
            Assert.Equal(2, details.Candidates.Count);
            Assert.Equal(initialSnapshotId + 1, nodes.CurrentSnapshotId);
            return true;
        });
    }

    [Theory]
    [InlineData(double.NaN, 0)]
    [InlineData(0, double.PositiveInfinity)]
    public async Task HitTest_Should_Reject_Nonfinite_Coordinates_Without_A_Snapshot(double x, double y)
    {
        await HeadlessFixture.Dispatch(() =>
        {
            var roots = new ListRootsProvider(new Window());
            var nodes = new NodeRegistry();
            var initialSnapshotId = nodes.CurrentSnapshotId;
            var exception = Assert.Throws<InspectorRpcException>(() =>
                new CoordinateService(nodes, roots)
                    .HitTest(new HitTestRequest { X = x, Y = y }));

            Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
            Assert.Equal(initialSnapshotId, nodes.CurrentSnapshotId);
            return true;
        });
    }

    [Fact]
    public async Task Inspector_Endpoint_Should_Advertise_And_Route_HitTest()
    {
        await HeadlessFixture.Dispatch(async () =>
        {
            var window = new Window { Width = 40, Height = 30, Content = new Border { Background = Brushes.Red } };
            window.Show();
            try
            {
                global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                global::Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                var endpoint = new InspectorService(
                    AvaloniaCompat.Create(),
                    new NodeRegistry(),
                    new ListRootsProvider(window),
                    new TopLevelJournal(),
                    new UiDispatcher());

                Assert.True(endpoint.BuildCapabilities().Tools["hit-test"]);
                var result = Assert.IsType<HitTestResult>(await endpoint.HandleAsync(
                    Request(ProtocolMethods.HitTest, new HitTestRequest { X = 5, Y = 5 }),
                    CancellationToken.None));
                Assert.NotEmpty(result.Entries);
            }
            finally
            {
                window.Close();
            }
            return true;
        });
    }

    private static JsonRpcRequest Request<T>(string method, T value)
        => new()
        {
            Method = method,
            Params = JsonSerializer.SerializeToElement(value, InspectorJson.Options),
        };

    private static void AssertUnchanged(TreeFingerprint before, TreeFingerprint after)
    {
        var digest = ChangeDiff.Diff(before, after, [], 0, null, 0);
        Assert.Empty(digest.NodesAdded);
        Assert.Empty(digest.NodesRemoved);
        Assert.Empty(digest.PropertyChanges);
        Assert.Empty(digest.TopLevelChanges);
    }
}
