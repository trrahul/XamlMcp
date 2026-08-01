using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Dispatch;
using XamlMcp.Wpf.Nodes;
using XamlMcp.Wpf.Observation;
using Xunit;

namespace XamlMcp.Wpf.Tests.Observation;

public sealed class WpfObservationServiceTests
{
    [Fact]
    public async Task Observe_Should_Diff_Settle_Merge_Journal_And_Create_A_Fresh_Scoped_Snapshot()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(async () =>
        {
            var label = new TextBlock { Name = "label", Text = "before" };
            var root = new Border { Name = "root", Width = 60, Height = 30, Child = label };
            using var source = Host(root, 60, 30);
            Layout(root, 60, 30);
            var harness = Create(root);
            var scope = Snapshot(harness.Nodes, label);
            var priorSnapshot = scope.SnapshotId;

            var observed = await harness.Service.RunObservedAsync(
                new ObserveOptionsDto { SettleMs = 1, Snapshot = "targetSubtree" },
                scope,
                () =>
                {
                    label.Text = "after";
                    harness.Journal.Record("popup-opened", "Popup", "menu");
                    harness.Journal.Record("popup-closed", "Popup", "menu");
                    return 7;
                });

            Assert.Equal(7, observed.Result);
            Assert.NotNull(observed.Digest);
            Assert.Equal(1, observed.Digest.SettleMs);
            Assert.Contains(observed.Digest.PropertyChanges,
                change => change.Node.Name == "label" && change.Property == "text");
            Assert.Equal(2, observed.Digest.TopLevelChangesTotal);
            Assert.NotNull(observed.Snapshot);
            Assert.True(observed.Snapshot.Tree.SnapshotId > priorSnapshot);
            Assert.Equal("label", Assert.Single(observed.Snapshot.Tree.Roots).Name);
            return 0;
        });
    }

    [Fact]
    public async Task Disabled_Observe_Should_Skip_Work_While_Invalid_Options_Fail_Before_Mutation()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(async () =>
        {
            var root = new Border();
            var harness = Create(root);
            var mutations = 0;
            var disabled = await harness.Service.RunObservedAsync(
                new ObserveOptionsDto { Enabled = false }, null,
                () => ++mutations);
            Assert.Null(disabled.Digest);
            Assert.Null(disabled.Snapshot);

            var exception = await Assert.ThrowsAsync<InspectorRpcException>(() =>
                harness.Service.RunObservedAsync(
                    new ObserveOptionsDto { Enabled = false, Snapshot = "bad" }, null,
                    () => ++mutations));
            Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
            Assert.Equal(1, mutations);
            return 0;
        });
    }

    [Fact]
    public async Task Pixel_Hash_Should_Report_A_Render_Change_And_Clamp_The_Settle_Window()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(async () =>
        {
            var root = new Border { Width = 20, Height = 20, Background = Brushes.Red };
            using var source = Host(root, 20, 20);
            Layout(root, 20, 20);
            var harness = Create(root);

            var observed = await harness.Service.RunObservedAsync(
                new ObserveOptionsDto { SettleMs = -10, PixelHash = true }, null,
                () => { root.Background = Brushes.Blue; return 1; });

            Assert.NotNull(observed.Digest);
            Assert.Equal(0, observed.Digest.SettleMs);
            Assert.NotNull(observed.Digest.RenderChanged);
            Assert.NotEmpty(observed.Digest.RenderChanged);
            return 0;
        });
    }

    [Fact]
    public async Task A_Popup_Opened_And_Closed_Inside_The_Window_Should_Survive_In_The_Journal()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(async () =>
        {
            var target = new Button { Name = "target", Width = 30, Height = 20 };
            var popup = new Popup
            {
                PlacementTarget = target,
                Child = new Border { Name = "briefPopup", Width = 10, Height = 10 },
            };
            var root = new Grid { Width = 40, Height = 30, Children = { target, popup } };
            using var source = Host(root, 40, 30);
            Layout(root, 40, 30);
            var harness = Create(root);

            var observed = await harness.Service.RunObservedAsync(
                new ObserveOptionsDto { SettleMs = 0 }, null,
                async () =>
                {
                    popup.IsOpen = true;
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    popup.IsOpen = false;
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    return 1;
                });

            Assert.NotNull(observed.Digest);
            Assert.Contains(observed.Digest.TopLevelChanges,
                change => change.Kind == "popup-opened" && change.Name == "briefPopup");
            Assert.Contains(observed.Digest.TopLevelChanges,
                change => change.Kind == "popup-closed" && change.Name == "briefPopup");
            return 0;
        });
    }

    [Fact]
    public async Task Endpoint_Should_Attach_And_Omit_Observation_For_Every_Wpf_Mutation()
    {
        await using var fixture = new WpfStaFixture();
        HwndSource? source = null;
        try
        {
            var root = await fixture.InvokeAsync(() =>
            {
                var check = new CheckBox { Name = "check", Width = 50, Height = 20 };
                source = Host(check, 50, 20);
                Layout(check, 50, 20);
                return check;
            });
            var endpoint = new WpfInspectorEndpoint(
                new WpfDispatcher(fixture.Dispatcher), new StaticRoots(root));
            Assert.True(endpoint.BuildCapabilities().Tools["observe"]);
            var tree = Assert.IsType<TreeResult>(await endpoint.HandleAsync(
                Request("getTree", new TreeRequest()), CancellationToken.None));
            var target = new NodeRef(tree.SnapshotId, tree.Roots[0].NodeId);

            var set = Assert.IsType<SetPropResult>(await endpoint.HandleAsync(
                Request("setProp", new SetPropRequest
                {
                    Target = new TargetDto { SnapshotId = target.SnapshotId, NodeId = target.NodeId },
                    Owner = nameof(FrameworkElement),
                    Name = "Width",
                    Value = new ValueDto(ValueKind.Number, "40", null, null, false),
                    Observe = new ObserveOptionsDto { SettleMs = 0 },
                }), CancellationToken.None));
            Assert.NotNull(set.Digest);

            var input = Assert.IsType<InputResult>(await endpoint.HandleAsync(
                Request("input", new InputRequest
                {
                    Target = new TargetDto { SnapshotId = target.SnapshotId, NodeId = target.NodeId },
                    Kind = "type",
                    Text = "x",
                    Observe = new ObserveOptionsDto { Enabled = false },
                }), CancellationToken.None));
            Assert.Null(input.Digest);

            var action = Assert.IsType<ActionResult>(await endpoint.HandleAsync(
                Request("invokeAction", new ActionRequest
                {
                    Target = new TargetDto { SnapshotId = target.SnapshotId, NodeId = target.NodeId },
                    Pattern = "toggle",
                    Observe = new ObserveOptionsDto { SettleMs = 0 },
                }), CancellationToken.None));
            Assert.NotNull(action.Digest);
        }
        finally
        {
            await fixture.InvokeAsync(() =>
            {
                source?.Dispose();
                return 0;
            });
        }
    }

    [Fact]
    public async Task Queued_Observation_Timeout_Should_Abort_Before_Mutation()
    {
        await using var fixture = new WpfStaFixture();
        var harness = await fixture.InvokeAsync(() => Create(new Border()));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        _ = fixture.Dispatcher.BeginInvoke(() =>
        {
            entered.SetResult();
            release.Wait();
        }, DispatcherPriority.Send);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var mutations = 0;
        var dispatcher = new WpfDispatcher(fixture.Dispatcher);
        try
        {
            var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => dispatcher.RunAsync(
                async () => (await harness.Service.RunObservedAsync(
                    new ObserveOptionsDto { SettleMs = 50 },
                    null,
                    () => Interlocked.Increment(ref mutations))).Result,
                timeout: TimeSpan.FromMilliseconds(20)));
            Assert.Equal(InspectorErrorCode.AppUnresponsive, exception.Code);
            Assert.Equal(0, Volatile.Read(ref mutations));
        }
        finally
        {
            release.Set();
        }
    }

    [Fact]
    public async Task Started_Observation_Timeout_Should_Hold_The_Gate_Until_Settle_Completes()
    {
        await using var fixture = new WpfStaFixture();
        var harness = await fixture.InvokeAsync(() => Create(new Border()));
        var mutations = 0;
        var finished = 0;
        var overlapped = 0;
        var dispatcher = new WpfDispatcher(fixture.Dispatcher);

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => dispatcher.RunAsync(
            async () =>
            {
                var observed = await harness.Service.RunObservedAsync(
                    new ObserveOptionsDto { SettleMs = 100 },
                    null,
                    () => Interlocked.Increment(ref mutations));
                Volatile.Write(ref finished, 1);
                return observed.Result;
            },
            timeout: TimeSpan.FromMilliseconds(20)));
        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, exception.Code);
        Assert.Equal(1, Volatile.Read(ref mutations));

        await dispatcher.RunAsync(() =>
        {
            if (Volatile.Read(ref finished) == 0)
            {
                Interlocked.Increment(ref overlapped);
            }
            return 0;
        });
        Assert.Equal(1, Volatile.Read(ref finished));
        Assert.Equal(0, Volatile.Read(ref overlapped));
    }

    private static Harness Create(DependencyObject root)
    {
        var nodes = new WpfNodeRegistry();
        var roots = new StaticRoots(root);
        var journal = new WpfTopLevelJournal();
        var tree = new WpfTreeService(nodes, roots);
        return new Harness(
            new WpfObservationService(nodes, roots, journal, tree),
            nodes,
            journal);
    }

    private static NodeRef Snapshot(WpfNodeRegistry nodes, DependencyObject node)
        => new(nodes.BeginSnapshot(), nodes.Record(node));

    private static JsonRpcRequest Request(string method, object parameters)
        => new()
        {
            Method = method,
            Params = JsonSerializer.SerializeToElement(parameters, InspectorJson.Options),
        };

    private static HwndSource Host(Visual root, int width, int height)
        => new(new HwndSourceParameters("observation-host")
        {
            Width = width,
            Height = height,
            WindowStyle = 0,
        }) { RootVisual = root };

    private static void Layout(FrameworkElement root, double width, double height)
    {
        root.Measure(new Size(width, height));
        root.Arrange(new Rect(0, 0, width, height));
        root.UpdateLayout();
    }

    private sealed record Harness(
        WpfObservationService Service,
        WpfNodeRegistry Nodes,
        WpfTopLevelJournal Journal);

    private sealed class StaticRoots(params DependencyObject[] roots) : IWpfRootsProvider
    {
        public IReadOnlyList<DependencyObject> GetRoots() => roots;
    }
}
