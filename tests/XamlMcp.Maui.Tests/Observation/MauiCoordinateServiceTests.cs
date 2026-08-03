using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using System.Text.Json;
using XamlMcp.Maui.Dispatch;
using XamlMcp.Maui.Nodes;
using XamlMcp.Maui.Observation;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Maui.Tests.Observation;

public sealed class MauiCoordinateServiceTests
{
    [Fact]
    public void HitTest_Should_Order_Containing_Bounds_Deepest_First_In_One_Unchanged_Snapshot()
    {
        var leaf = new Label { AutomationId = "leaf" };
        var container = new Grid { AutomationId = "container" };
        container.Children.Add(leaf);
        var scope = new Grid { AutomationId = "scope" };
        scope.Children.Add(container);
        Arrange(scope, container, leaf);
        var roots = new Roots(scope);
        var nodes = new MauiNodeRegistry();
        var initialSnapshotId = nodes.CurrentSnapshotId;
        var before = MauiTreeFingerprint.Capture([scope]);

        var result = new MauiCoordinateService(nodes, roots).HitTest(new HitTestRequest
        {
            Root = new TargetDto { Name = "scope" },
            X = 16,
            Y = 16,
        });

        Assert.Equal(initialSnapshotId + 1, result.SnapshotId);
        Assert.Equal("leaf", result.Entries[0].Name);
        Assert.Equal("scope", result.Entries[^1].Name);
        Assert.All(result.Entries,
            entry => Assert.Equal(result.SnapshotId, entry.Reference.SnapshotId));
        AssertUnchanged(before, MauiTreeFingerprint.Capture([scope]));
    }

    [Fact]
    public void HitTest_Should_Return_An_Empty_Fresh_Snapshot_Outside_The_Root()
    {
        var root = new Grid();
        ((IView)root).Arrange(new Rect(0, 0, 40, 30));
        var roots = new Roots(root);
        var nodes = new MauiNodeRegistry();
        var initialSnapshotId = nodes.CurrentSnapshotId;

        var result = new MauiCoordinateService(nodes, roots)
            .HitTest(new HitTestRequest { X = 100, Y = 100 });

        Assert.Empty(result.Entries);
        Assert.Equal(initialSnapshotId + 1, result.SnapshotId);
    }

    [Fact]
    public void HitTest_Should_Apply_Logical_Translation_And_Scale_When_No_Platform_View_Exists()
    {
        var leaf = new Label
        {
            AutomationId = "transformed-leaf",
            AnchorX = 0,
            AnchorY = 0,
            TranslationX = 20,
            TranslationY = 10,
            Scale = 2,
        };
        var root = new Grid { AutomationId = "root" };
        root.Children.Add(leaf);
        ((IView)root).Arrange(new Rect(0, 0, 100, 80));
        ((IView)leaf).Arrange(new Rect(5, 5, 10, 10));

        var result = new MauiCoordinateService(new MauiNodeRegistry(), new Roots(root))
            .HitTest(new HitTestRequest { X = 35, Y = 25 });

        var hit = Assert.Single(result.Entries, entry => entry.Name == "transformed-leaf");
        Assert.Equal(new RectDto(25, 15, 20, 20), hit.Bounds);
    }

    [Theory]
    [InlineData(2.5, 2.5)]
    [InlineData(double.NaN, 1)]
    [InlineData(double.PositiveInfinity, 1)]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    public void HitTest_Should_Return_Only_Positive_Finite_Provider_Scaling(
        double providerScaling,
        double expectedScaling)
    {
        var root = new Grid();
        ((IView)root).Arrange(new Rect(0, 0, 40, 30));

        var result = new MauiCoordinateService(
                new MauiNodeRegistry(),
                new Roots(root),
                new ScaledBoundsProvider(providerScaling))
            .HitTest(new HitTestRequest { X = 5, Y = 5 });

        Assert.Equal(expectedScaling, result.Scaling);
    }

    [Fact]
    public void HitTest_Should_Reject_Ambiguous_Implicit_Roots_With_Bounded_Candidates()
    {
        var roots = new Roots(
            new Grid { AutomationId = "first" },
            new Grid { AutomationId = "second" });
        var nodes = new MauiNodeRegistry();
        var initialSnapshotId = nodes.CurrentSnapshotId;

        var exception = Assert.Throws<InspectorRpcException>(() =>
            new MauiCoordinateService(nodes, roots)
                .HitTest(new HitTestRequest { X = 1, Y = 1 }));

        Assert.Equal(InspectorErrorCode.AmbiguousTarget, exception.Code);
        Assert.Equal(2, Assert.IsType<AmbiguousTargetDetails>(exception.Details).Candidates.Count);
        Assert.Equal(initialSnapshotId + 1, nodes.CurrentSnapshotId);
    }

    [Theory]
    [InlineData(double.NaN, 0)]
    [InlineData(0, double.NegativeInfinity)]
    public void HitTest_Should_Reject_Nonfinite_Coordinates_Without_A_Snapshot(double x, double y)
    {
        var roots = new Roots(new Grid());
        var nodes = new MauiNodeRegistry();
        var initialSnapshotId = nodes.CurrentSnapshotId;

        var exception = Assert.Throws<InspectorRpcException>(() =>
            new MauiCoordinateService(nodes, roots)
                .HitTest(new HitTestRequest { X = x, Y = y }));

        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
        Assert.Equal(initialSnapshotId, nodes.CurrentSnapshotId);
    }

    [Fact]
    public async Task Maui_Endpoint_Should_Advertise_And_Route_HitTest()
    {
        var root = new Grid();
        ((IView)root).Arrange(new Rect(0, 0, 40, 30));
        var endpoint = new MauiInspectorEndpoint(
            new MauiDispatcher(new InlineDispatcher()),
            new Roots(root));

        Assert.True(endpoint.BuildCapabilities().Tools["hit-test"]);
        var result = Assert.IsType<HitTestResult>(await endpoint.HandleAsync(
            Request(ProtocolMethods.HitTest, new HitTestRequest { X = 5, Y = 5 }),
            CancellationToken.None));
        Assert.NotEmpty(result.Entries);
    }

    [Fact]
    public async Task Maui_Endpoint_Should_Hit_The_Visible_Page_Of_A_Window_Root()
    {
        var content = new Grid { AutomationId = "window-content" };
        var page = new ContentPage
        {
            AutomationId = "window-page",
            Content = content,
        };
        var window = new Window(page);
        ((IView)page).Arrange(new Rect(0, 0, 100, 80));
        ((IView)content).Arrange(new Rect(0, 0, 100, 80));
        var endpoint = new MauiInspectorEndpoint(
            new MauiDispatcher(new InlineDispatcher()),
            new Roots(window));

        var result = Assert.IsType<HitTestResult>(await endpoint.HandleAsync(
            Request(ProtocolMethods.HitTest, new HitTestRequest { X = 5, Y = 5 }),
            CancellationToken.None));

        Assert.Equal("window-content", result.Entries[0].Name);
        Assert.Equal(nameof(Window), result.Entries[^1].Type);
    }

    [Fact]
    public void HitTest_Should_Preserve_An_Exact_Window_As_The_Returned_Root()
    {
        var content = new Grid { AutomationId = "exact-window-content" };
        var page = new ContentPage { Content = content };
        var window = new Window(page);
        ((IView)page).Arrange(new Rect(0, 0, 100, 80));
        ((IView)content).Arrange(new Rect(0, 0, 100, 80));
        var nodes = new MauiNodeRegistry();
        var referenceSnapshot = nodes.BeginSnapshot();
        var windowNodeId = nodes.Record(window);

        var result = new MauiCoordinateService(nodes, new Roots(window)).HitTest(
            new HitTestRequest
            {
                Root = new TargetDto
                {
                    SnapshotId = referenceSnapshot,
                    NodeId = windowNodeId,
                },
                X = 5,
                Y = 5,
            });

        var returnedRoot = result.Entries[^1];
        Assert.Equal(nameof(Window), returnedRoot.Type);
        Assert.Equal(windowNodeId, returnedRoot.Reference.NodeId);
        Assert.Equal(result.SnapshotId, returnedRoot.Reference.SnapshotId);
    }

    [Fact]
    public void HitTest_Should_Prune_Children_Of_An_Invisible_Ancestor()
    {
        var leaf = new Label { AutomationId = "hidden-descendant" };
        var hidden = new Grid { IsVisible = false };
        hidden.Children.Add(leaf);
        var root = new Grid { AutomationId = "visible-root" };
        root.Children.Add(hidden);
        ((IView)root).Arrange(new Rect(0, 0, 100, 80));
        ((IView)hidden).Arrange(new Rect(0, 0, 100, 80));
        ((IView)leaf).Arrange(new Rect(0, 0, 20, 20));

        var result = new MauiCoordinateService(new MauiNodeRegistry(), new Roots(root))
            .HitTest(new HitTestRequest { X = 5, Y = 5 });

        Assert.DoesNotContain(result.Entries, entry => entry.Name == "hidden-descendant");
    }

    private static JsonRpcRequest Request<T>(string method, T value)
        => new()
        {
            Method = method,
            Params = JsonSerializer.SerializeToElement(value, InspectorJson.Options),
        };

    private static void Arrange(Grid scope, Grid container, Label leaf)
    {
        ((IView)scope).Arrange(new Rect(0, 0, 100, 80));
        ((IView)container).Arrange(new Rect(10, 10, 60, 50));
        ((IView)leaf).Arrange(new Rect(5, 5, 20, 20));
    }

    private static void AssertUnchanged(MauiTreeFingerprint before, MauiTreeFingerprint after)
    {
        var digest = MauiChangeDiff.Diff(before, after, [], 0, null, 0);
        Assert.Empty(digest.NodesAdded);
        Assert.Empty(digest.NodesRemoved);
        Assert.Empty(digest.PropertyChanges);
        Assert.Empty(digest.TopLevelChanges);
    }

    private sealed class Roots(params IVisualTreeElement[] roots) : IMauiRootsProvider
    {
        public IReadOnlyList<IVisualTreeElement> GetRoots() => roots;
    }

    private sealed class ScaledBoundsProvider(double scaling) : IMauiCoordinateBoundsProvider
    {
        private readonly MauiCoordinateBoundsProvider _bounds = new();

        public bool TryGetBounds(
            IVisualTreeElement node,
            IVisualTreeElement root,
            out RectDto bounds)
            => _bounds.TryGetBounds(node, root, out bounds);

        public bool TryGetScaling(IVisualTreeElement root, out double result)
        {
            result = scaling;
            return true;
        }
    }

    private sealed class InlineDispatcher : IDispatcher
    {
        public bool IsDispatchRequired => false;
        public bool Dispatch(Action action) { action(); return true; }
        public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);
        public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
    }
}
