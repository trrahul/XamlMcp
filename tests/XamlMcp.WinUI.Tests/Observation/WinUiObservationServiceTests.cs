using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Interaction;
using XamlMcp.WinUI.Nodes;
using XamlMcp.WinUI.Observation;
using XamlMcp.WinUI.Windows;
using Xunit;

namespace XamlMcp.WinUI.Tests.Observation;

public sealed class WinUiObservationServiceTests
{
    [Fact]
    public async Task Observe_Should_Diff_Settle_Merge_Journal_And_Create_A_Fresh_Snapshot()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var label = new TextBlock { Name = "observeLabel", Text = "before" };
            root.Children.Add(label);
            var windows = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = windows.Register(window);
            try
            {
                var harness = Create(windows);
                var scope = Snapshot(harness.Nodes, label);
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
                Assert.Contains(observed.Digest!.PropertyChanges,
                    change => change.Node.Name == "observeLabel" && change.Property == "text");
                Assert.Equal(2, observed.Digest.TopLevelChangesTotal);
                Assert.Equal(1, observed.Digest.SettleMs);
                Assert.True(observed.Snapshot!.Tree.SnapshotId > scope.SnapshotId);
                Assert.Equal("observeLabel", Assert.Single(observed.Snapshot.Tree.Roots).Name);
            }
            finally { root.Children.Remove(label); }
            return true;
        });
    }

    [Fact]
    public async Task Observe_Should_Capture_A_Dependant_Animation_After_The_Settle_Window()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var probe = new Border { Name = "animationProbe", Width = 20, Height = 20, Opacity = 1 };
            root.Children.Add(probe);
            root.UpdateLayout();
            var windows = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = windows.Register(window);
            try
            {
                var animation = new DoubleAnimation
                {
                    To = 0.25,
                    Duration = TimeSpan.FromMilliseconds(40),
                    EnableDependentAnimation = true,
                };
                Storyboard.SetTarget(animation, probe);
                Storyboard.SetTargetProperty(animation, "Opacity");
                var storyboard = new Storyboard();
                storyboard.Children.Add(animation);
                var harness = Create(windows);

                var observed = await harness.Service.RunObservedAsync(
                    new ObserveOptionsDto { SettleMs = 100 }, null,
                    () => { storyboard.Begin(); return 1; });

                Assert.Contains(observed.Digest!.PropertyChanges, change =>
                    change.Node.Name == "animationProbe" && change.Property == "opacity"
                    && change.OldValue == "1" && change.NewValue == "0.25");
            }
            finally { root.Children.Remove(probe); }
            return true;
        });
    }

    [Fact]
    public async Task Observe_Should_Skip_Disabled_Work_Validate_Options_Clamp_And_Hash_Render_Changes()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var probe = new Border
            {
                Name = "hashProbe", Width = 20, Height = 20,
                Background = new SolidColorBrush(Colors.Red),
            };
            root.Children.Add(probe);
            root.UpdateLayout();
            var windows = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = windows.Register(window);
            try
            {
                var harness = Create(windows);
                var mutations = 0;
                var disabled = await harness.Service.RunObservedAsync(
                    new ObserveOptionsDto { Enabled = false }, null, () => ++mutations);
                Assert.Null(disabled.Digest);

                var invalid = await Assert.ThrowsAsync<InspectorRpcException>(() =>
                    harness.Service.RunObservedAsync(
                        new ObserveOptionsDto { Snapshot = "bad" }, null, () => ++mutations));
                Assert.Equal(InspectorErrorCode.InvalidQuery, invalid.Code);
                Assert.Equal(1, mutations);

                var hashed = await harness.Service.RunObservedAsync(
                    new ObserveOptionsDto { SettleMs = -10, PixelHash = true }, null,
                    () => { probe.Background = new SolidColorBrush(Colors.Blue); return 1; });
                Assert.Equal(0, hashed.Digest!.SettleMs);
                Assert.NotEmpty(hashed.Digest.RenderChanged!);
                Assert.Equal(5000, WinUiObservationService.EffectiveSettleMs(
                    new ObserveOptionsDto { SettleMs = 6000 }));
                Assert.Equal(250, WinUiObservationService.EffectiveSettleMs(null));

                var cancelledMutations = 0;
                using var cancellation = new CancellationTokenSource();
                cancellation.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    harness.Service.RunObservedAsync(
                        new ObserveOptionsDto { SettleMs = 100 }, null,
                        () => ++cancelledMutations,
                        cancellation.Token));
                Assert.Equal(0, cancelledMutations);
            }
            finally { root.Children.Remove(probe); }
            return true;
        });
    }

    [Fact]
    public async Task Observe_Should_Capture_State_Exposed_By_A_Custom_Automation_Provider()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var toggle = new ProviderToggleElement { Name = "providerToggle" };
            root.Children.Add(toggle);
            var windows = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = windows.Register(window);
            try
            {
                root.UpdateLayout();
                var harness = Create(windows);
                var toggleRef = Snapshot(harness.Nodes, toggle);
                var actions = new WinUiActionService(harness.Nodes);

                var observed = await harness.Service.RunObservedAsync(
                    new ObserveOptionsDto { SettleMs = 0 },
                    toggleRef,
                    () => actions.InvokeAction(new ActionRequest
                    {
                        Ref = toggleRef,
                        Pattern = "toggle",
                    }));

                Assert.Contains(observed.Digest!.PropertyChanges, change =>
                    change.Node.Name == "providerToggle"
                    && change.Property == "isChecked"
                    && change.OldValue == "false"
                    && change.NewValue == "true");
            }
            finally { root.Children.Remove(toggle); }
            return true;
        });
    }

    [Fact]
    public async Task RunObservedAsync_Should_Classify_Cancellation_After_Mutation_As_Indeterminate()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var windows = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = windows.Register(window);
            var harness = Create(windows);
            using var cancellation = new CancellationTokenSource();

            var exception = await Assert.ThrowsAsync<InspectorRpcException>(() =>
                harness.Service.RunObservedAsync(
                    new ObserveOptionsDto { SettleMs = 100 },
                    null,
                    () =>
                    {
                        cancellation.Cancel();
                        return 42;
                    },
                    cancellation.Token));

            Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, exception.Code);
            return true;
        });
    }

    [Fact]
    public async Task RunObservedAsync_Should_Preserve_Cancellation_Thrown_By_The_Mutation()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var windows = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = windows.Register(window);
            var harness = Create(windows);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                harness.Service.RunObservedAsync<int>(
                    new ObserveOptionsDto { SettleMs = 100 },
                    null,
                    () => Task.FromCanceled<int>(cancellation.Token),
                    CancellationToken.None));
            return true;
        });
    }

    private static Harness Create(WinUiWindowRegistry windows)
    {
        var nodes = new WinUiNodeRegistry(windows.PrimaryWindow!.DispatcherQueue);
        var roots = new WinUiPopupRegistry(windows);
        var journal = new WinUiTopLevelJournal();
        var tree = new WinUiTreeService(nodes, roots);
        return new Harness(
            new WinUiObservationService(nodes, roots, windows, journal, tree),
            nodes,
            journal);
    }

    private static NodeRef Snapshot(WinUiNodeRegistry nodes, DependencyObject node)
        => new(nodes.BeginSnapshot(), nodes.Record(node));

    private sealed record Harness(
        WinUiObservationService Service,
        WinUiNodeRegistry Nodes,
        WinUiTopLevelJournal Journal);

    private sealed class ProviderToggleElement : FrameworkElement
    {
        public bool IsOn { get; set; }
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(ProviderToggleElement owner)
            : FrameworkElementAutomationPeer(owner), IToggleProvider
        {
            public ToggleState ToggleState => owner.IsOn ? ToggleState.On : ToggleState.Off;
            public void Toggle() => owner.IsOn = !owner.IsOn;
            protected override object? GetPatternCore(PatternInterface patternInterface)
                => patternInterface == PatternInterface.Toggle ? this : base.GetPatternCore(patternInterface);
        }
    }
}
