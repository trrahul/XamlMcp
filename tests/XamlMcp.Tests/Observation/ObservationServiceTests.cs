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

/// <summary>The observe cycle: fingerprint → mutate → settle → fingerprint → diff, plus
/// the journal merge, scoped snapshot and pixel hash. Settle windows are short (25 ms)
/// because there is no public DispatcherTimer fast-forward on either Avalonia line.</summary>
public class ObservationServiceTests
{
    private sealed record Harness(
        ObservationService Service, NodeRegistry Registry, TopLevelJournal Journal);

    private static Harness CreateHarness(Window window)
    {
        var registry = new NodeRegistry();
        var journal = new TopLevelJournal();
        var roots = new ListRootsProvider(window);
        return new Harness(
            new ObservationService(registry, roots, journal, new TreeService(registry, roots)),
            registry, journal);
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
            harness.Journal.Dispose();
            return (observed.Result, observed.Digest);
        });

        Assert.Equal(1, result);
        Assert.NotNull(digest);
        var change = Assert.Single(digest.PropertyChanges,
            c => c.Node.Name == "panel" && c.Property == "isVisible");
        Assert.Equal("true", change.OldValue);
        Assert.Equal("false", change.NewValue);
        Assert.Equal(25, digest.SettleMs);
        // PixelHash was not requested: renderChanged must be absent (null), never [].
        Assert.Null(digest.RenderChanged);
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
            harness.Journal.Dispose();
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
            // Open AND close inside the observed window - both fingerprints agree, so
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
            harness.Journal.Dispose();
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
            harness.Journal.Dispose();
            return observed.Digest;
        });

        Assert.NotNull(digest);
        Assert.Equal(ProtocolDigestRules.MaxEntriesPerCategory, digest.NodesAdded.Count);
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
            harness.Journal.Dispose();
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
            harness.Journal.Dispose();
            return (scope.SnapshotId, observed.Snapshot);
        });

        Assert.NotNull(snapshot);
        Assert.NotEqual(scopeSnapshotId, snapshot.Tree.SnapshotId);
        var root = Assert.Single(snapshot.Tree.Roots);
        Assert.Equal("Border", root.Type);
        Assert.Equal("panel", root.Name);
    }

    [Fact]
    public async Task An_Unknown_Snapshot_Option_Should_Be_Rejected_Even_When_Observation_Is_Disabled()
    {
        // Garbage in the request is garbage regardless of the enabled flag - fail fast,
        // consistent with every other option validation.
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
                    new ObserveOptionsDto { Enabled = false, Snapshot = "garbage" }, null,
                    () => { ran = true; return 1; });
            }
            catch (InspectorRpcException ex)
            {
                thrownCode = ex.Code;
            }

            window.Close();
            harness.Journal.Dispose();
            return (thrownCode, ran);
        });

        Assert.Equal(InspectorErrorCode.InvalidQuery, code);
        Assert.False(mutated);
    }

    [Fact]
    public async Task A_Window_Closed_During_The_Mutation_Should_Report_RenderChanged()
    {
        var digest = await HeadlessFixture.Dispatch(async () =>
        {
            var mainWindow = new Window { Width = 100, Height = 100 };
            mainWindow.Show();
            var secondWindow = new Window { Width = 100, Height = 100, Content = new TextBlock { Text = "bye" } };
            secondWindow.Show();

            var registry = new NodeRegistry();
            var journal = new TopLevelJournal();
            var roots = new ListRootsProvider(mainWindow, secondWindow);
            var service = new ObservationService(
                registry, roots, journal, new TreeService(registry, roots));

            var observed = await service.RunObservedAsync(
                new ObserveOptionsDto { SettleMs = 25, PixelHash = true }, null,
                () => { secondWindow.Close(); return 1; });

            mainWindow.Close();
            journal.Dispose();
            return observed.Digest;
        });

        Assert.NotNull(digest);
        Assert.NotNull(digest.RenderChanged);
        Assert.Contains(digest.RenderChanged, name => name.Contains("Window"));
    }

    [Fact]
    public async Task Calling_SetProp_Via_HandleAsync_Should_Attach_A_Digest()
    {
        var result = await HeadlessFixture.Dispatch(async () =>
        {
            var panel = new Border { Name = "panel", Child = new TextBlock { Text = "inside" } };
            var window = new Window { Width = 200, Height = 100, Content = panel };
            window.Show();

            var journal = new TopLevelJournal();
            var service = new InspectorService(
                AvaloniaCompat.Create(), new NodeRegistry(), new ListRootsProvider(window),
                journal, new UiDispatcher());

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
            journal.Dispose();
            return response;
        });

        Assert.NotNull(result.Digest);
        Assert.Contains(result.Digest.PropertyChanges,
            c => c.Node.Name == "panel" && c.Property == "isVisible" && c.NewValue == "false");
    }

    [Fact]
    public async Task All_Mutating_Methods_Should_Attach_And_Omit_Digests_Over_The_Rpc_Boundary()
    {
        var (pseudoDigest, actionDigest, disabledDigest) = await HeadlessFixture.Dispatch(async () =>
        {
            var checkBox = new CheckBox { Name = "check", Content = "Option" };
            var window = new Window { Width = 200, Height = 100, Content = checkBox };
            window.Show();

            var journal = new TopLevelJournal();
            var service = new InspectorService(
                AvaloniaCompat.Create(), new NodeRegistry(), new ListRootsProvider(window),
                journal, new UiDispatcher());

            var tree = Assert.IsType<TreeResult>(await service.HandleAsync(
                Request("getTree", new { }), CancellationToken.None));
            var checkId = FindNodeId(tree.Roots, "check")
                ?? throw new InvalidOperationException("check not found");
            var target = new { snapshotId = tree.SnapshotId, nodeId = checkId };

            var pseudo = Assert.IsType<PseudoClassResult>(await service.HandleAsync(
                Request("pseudoClass", new
                {
                    @ref = target, name = "custom", on = true, observe = new { settleMs = 25 },
                }),
                CancellationToken.None));

            var action = Assert.IsType<ActionResult>(await service.HandleAsync(
                Request("invokeAction", new
                {
                    @ref = target, pattern = "toggle", observe = new { settleMs = 25 },
                }),
                CancellationToken.None));

            var disabled = Assert.IsType<PseudoClassResult>(await service.HandleAsync(
                Request("pseudoClass", new
                {
                    @ref = target, name = "custom", on = false, observe = new { enabled = false },
                }),
                CancellationToken.None));

            window.Close();
            journal.Dispose();
            return (pseudo.Digest, action.Digest, disabled.Digest);
        });

        Assert.NotNull(pseudoDigest);
        Assert.Contains(pseudoDigest.PropertyChanges,
            c => c.Property == "classes" && c.NewValue!.Contains(":custom"));
        Assert.NotNull(actionDigest);
        Assert.Contains(actionDigest.PropertyChanges, c => c.Property == "classes");
        Assert.Null(disabledDigest);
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
            harness.Journal.Dispose();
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
