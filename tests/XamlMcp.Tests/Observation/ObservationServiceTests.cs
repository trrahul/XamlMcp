using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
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

/// <summary>The §8.5 observe cycle: fingerprint → mutate → settle → fingerprint → diff, plus
/// the journal merge, scoped snapshot and pixel hash. Settle windows are short (25 ms) —
/// there is no public DispatcherTimer fast-forward on either Avalonia line.</summary>
public class ObservationServiceTests
{
    private sealed record Harness(
        ObservationService Service, NodeRegistry Registry, PopupRegistry Popups);

    private static Harness CreateHarness(Window window)
    {
        var registry = new NodeRegistry();
        var popups = new PopupRegistry();
        var roots = new ListRootsProvider(window);
        return new Harness(
            new ObservationService(registry, roots, popups, new TreeService(registry, roots)),
            registry, popups);
    }

    private static NodeRef Snapshot(NodeRegistry registry, global::Avalonia.AvaloniaObject node)
    {
        var snapshotId = registry.BeginSnapshot();
        var nodeId = registry.Record(node);
        return new NodeRef(snapshotId, nodeId);
    }

    [Fact]
    public async Task Observing_A_Visibility_Mutation_Should_Report_The_Change()
    {
        var (result, digest) = await HeadlessFixture.Dispatch(async () =>
        {
            var panel = new Border { Name = "panel", Child = new TextBlock { Text = "inside" } };
            var window = new Window { Width = 200, Height = 100, Content = panel };
            window.Show();

            var harness = CreateHarness(window);
            var scope = Snapshot(harness.Registry, panel);
            var observed = await harness.Service.RunObservedAsync(
                new ObserveOptionsDto { SettleMs = 25 }, scope,
                () => { panel.IsVisible = false; return 1; });

            window.Close();
            harness.Popups.Dispose();
            return (observed.Result, observed.Digest);
        });

        Assert.Equal(1, result);
        Assert.NotNull(digest);
        var change = Assert.Single(digest.PropertyChanges,
            c => c.Node.Name == "panel" && c.Property == "isVisible");
        Assert.Equal("true", change.OldValue);
        Assert.Equal("false", change.NewValue);
        Assert.Equal(25, digest.SettleMs);
    }

    [Fact]
    public async Task Observe_Disabled_Should_Skip_The_Digest()
    {
        var (digest, snapshot) = await HeadlessFixture.Dispatch(async () =>
        {
            var panel = new Border { Name = "panel" };
            var window = new Window { Width = 200, Height = 100, Content = panel };
            window.Show();

            var harness = CreateHarness(window);
            var observed = await harness.Service.RunObservedAsync(
                new ObserveOptionsDto { Enabled = false }, null,
                () => { panel.IsVisible = false; return 1; });

            window.Close();
            harness.Popups.Dispose();
            return (observed.Digest, observed.Snapshot);
        });

        Assert.Null(digest);
        Assert.Null(snapshot);
    }

    [Fact]
    public async Task A_Transient_Flyout_Within_The_Settle_Window_Should_Still_Be_Reported()
    {
        var digest = await HeadlessFixture.Dispatch(async () =>
        {
            var popup = new Popup { Child = new TextBlock { Text = "flyout content" } };
            var stack = new StackPanel { Children = { popup } };
            var window = new Window { Width = 200, Height = 100, Content = stack };
            window.Show();

            var harness = CreateHarness(window);
            // §11: open AND close inside the observed window - both fingerprints agree, so
            // only the journal can report it.
            var observed = await harness.Service.RunObservedAsync(
                new ObserveOptionsDto { SettleMs = 25 }, null,
                () =>
                {
                    popup.IsOpen = true;
                    popup.IsOpen = false;
                    return 1;
                });

            window.Close();
            harness.Popups.Dispose();
            return observed.Digest;
        });

        Assert.NotNull(digest);
        Assert.Contains(digest.TopLevelChanges, c => c.Kind == "popup-opened");
        Assert.Contains(digest.TopLevelChanges, c => c.Kind == "popup-closed");
    }

    [Fact]
    public async Task A_Churning_List_Should_Be_Capped_In_The_Digest()
    {
        var digest = await HeadlessFixture.Dispatch(async () =>
        {
            var stack = new StackPanel();
            var window = new Window { Width = 200, Height = 400, Content = stack };
            window.Show();

            var harness = CreateHarness(window);
            var observed = await harness.Service.RunObservedAsync(
                new ObserveOptionsDto { SettleMs = 25 }, null,
                () =>
                {
                    for (var i = 0; i < 30; i++)
                    {
                        stack.Children.Add(new TextBlock { Text = $"row {i}" });
                    }

                    return 1;
                });

            window.Close();
            harness.Popups.Dispose();
            return observed.Digest;
        });

        Assert.NotNull(digest);
        Assert.Equal(ChangeDiff.MaxEntriesPerCategory, digest.NodesAdded.Count);
        Assert.Equal(30, digest.NodesAddedTotal);
    }

    [Fact]
    public async Task An_Unknown_Snapshot_Option_Should_Report_Invalid_Query_Before_Mutating()
    {
        var (code, mutated) = await HeadlessFixture.Dispatch(async () =>
        {
            var window = new Window { Width = 200, Height = 100 };
            window.Show();

            var harness = CreateHarness(window);
            var ran = false;
            InspectorErrorCode? thrownCode = null;
            try
            {
                await harness.Service.RunObservedAsync(
                    new ObserveOptionsDto { Snapshot = "everything", SettleMs = 0 }, null,
                    () => { ran = true; return 1; });
            }
            catch (InspectorRpcException ex)
            {
                thrownCode = ex.Code;
            }

            window.Close();
            harness.Popups.Dispose();
            return (thrownCode, ran);
        });

        Assert.Equal(InspectorErrorCode.InvalidQuery, code);
        Assert.False(mutated);
    }

    [Fact]
    public async Task A_Scoped_Snapshot_Should_Carry_A_New_SnapshotId()
    {
        var (scopeSnapshotId, snapshot) = await HeadlessFixture.Dispatch(async () =>
        {
            var panel = new Border { Name = "panel", Child = new TextBlock() };
            var window = new Window { Width = 200, Height = 100, Content = panel };
            window.Show();

            var harness = CreateHarness(window);
            var scope = Snapshot(harness.Registry, panel);
            var observed = await harness.Service.RunObservedAsync(
                new ObserveOptionsDto { SettleMs = 0, Snapshot = "targetSubtree" }, scope,
                () => 1);

            window.Close();
            harness.Popups.Dispose();
            return (scope.SnapshotId, observed.Snapshot);
        });

        Assert.NotNull(snapshot);
        Assert.NotEqual(scopeSnapshotId, snapshot.Tree.SnapshotId);
        var root = Assert.Single(snapshot.Tree.Roots);
        Assert.Equal("Border", root.Type);
        Assert.Equal("panel", root.Name);
    }

    [Fact]
    public async Task Calling_SetProp_Via_HandleAsync_Should_Attach_A_Digest()
    {
        var result = await HeadlessFixture.Dispatch(async () =>
        {
            var panel = new Border { Name = "panel", Child = new TextBlock { Text = "inside" } };
            var window = new Window { Width = 200, Height = 100, Content = panel };
            window.Show();

            var popups = new PopupRegistry();
            var service = new InspectorService(
                AvaloniaCompat.Create(), new NodeRegistry(), new ListRootsProvider(window),
                popups, new UiDispatcher());

            var tree = Assert.IsType<TreeResult>(await service.HandleAsync(
                Request("getTree", new { }), CancellationToken.None));
            var panelId = FindNodeId(tree.Roots, "panel")
                ?? throw new InvalidOperationException("panel not found");

            var response = Assert.IsType<SetPropResult>(await service.HandleAsync(
                Request("setProp", new
                {
                    @ref = new { snapshotId = tree.SnapshotId, nodeId = panelId },
                    name = "IsVisible",
                    value = new { kind = "boolean", text = "false" },
                    observe = new { settleMs = 25 },
                }),
                CancellationToken.None));

            window.Close();
            popups.Dispose();
            return response;
        });

        Assert.NotNull(result.Digest);
        Assert.Contains(result.Digest.PropertyChanges,
            c => c.Node.Name == "panel" && c.Property == "isVisible" && c.NewValue == "false");
    }

    [Fact]
    public async Task PixelHash_Should_Report_RenderChanged_For_A_Visual_Mutation()
    {
        var digest = await HeadlessFixture.Dispatch(async () =>
        {
            var fill = new Border { Background = Brushes.Red };
            var window = new Window { Width = 100, Height = 100, Content = fill };
            window.Show();

            var harness = CreateHarness(window);
            var observed = await harness.Service.RunObservedAsync(
                new ObserveOptionsDto { SettleMs = 25, PixelHash = true }, null,
                () => { fill.Background = Brushes.Blue; return 1; });

            window.Close();
            harness.Popups.Dispose();
            return observed.Digest;
        });

        Assert.NotNull(digest);
        Assert.NotNull(digest.RenderChanged);
        Assert.NotEmpty(digest.RenderChanged);
    }

    private static JsonRpcRequest Request(string method, object? @params)
        => new()
        {
            Method = method,
            Id = JsonSerializer.SerializeToElement(1),
            Params = JsonSerializer.SerializeToElement(@params, InspectorJson.Options),
        };

    private static int? FindNodeId(IReadOnlyList<TreeNodeDto> nodes, string name)
    {
        foreach (var node in nodes)
        {
            if (node.Name == name)
            {
                return node.NodeId;
            }

            if (node.Children is { } children && FindNodeId(children, name) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
