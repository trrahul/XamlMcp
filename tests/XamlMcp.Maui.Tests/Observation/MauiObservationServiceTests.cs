using Microsoft.Maui;
using Microsoft.Maui.Controls;
using System.Text;
using XamlMcp.Maui.Nodes;
using XamlMcp.Maui.Observation;
using XamlMcp.Maui.Platform;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Maui.Tests.Observation;

public sealed class MauiObservationServiceTests
{
    [Fact]
    public async Task Observe_Should_Diff_Transient_Changes_And_Create_A_Fresh_Target_Snapshot()
    {
        var label = new Label { AutomationId = "label", Text = "before" };
        var root = new Grid { AutomationId = "root", Children = { label } };
        var harness = Create(root);
        var reference = Snapshot(harness.Nodes, label);

        var observed = await harness.Service.RunObservedAsync(
            new ObserveOptionsDto { SettleMs = 1, Snapshot = "targetSubtree" },
            reference,
            _ =>
            {
                label.Text = "after";
                var brief = new Label { AutomationId = "brief" };
                root.Children.Add(brief);
                root.Children.Remove(brief);
                return Task.FromResult(7);
            },
            CancellationToken.None);

        Assert.Equal(7, observed.Result);
        Assert.Contains(observed.Digest!.PropertyChanges,
            change => change.Node.Name == "label" && change.Property == "text");
        Assert.True(observed.Digest.TopLevelChangesTotal >= 2);
        Assert.Contains(observed.Digest.TopLevelChanges, change => change.Kind == "child-added");
        Assert.Contains(observed.Digest.TopLevelChanges, change => change.Kind == "child-removed");
        Assert.True(observed.Snapshot!.Tree.SnapshotId > reference.SnapshotId);
        Assert.Equal("label", Assert.Single(observed.Snapshot.Tree.Roots).Name);
        var stale = Assert.Throws<InspectorRpcException>(() => harness.Nodes.Resolve(reference));
        Assert.Equal(InspectorErrorCode.StaleSnapshot, stale.Code);
    }

    [Fact]
    public async Task Disabled_Observation_Should_Skip_While_Invalid_Options_Fail_Before_Mutation()
    {
        var harness = Create(new Grid());
        var mutations = 0;

        var disabled = await harness.Service.RunObservedAsync(
            new ObserveOptionsDto { Enabled = false }, null,
            _ => Task.FromResult(++mutations), CancellationToken.None);
        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() =>
            harness.Service.RunObservedAsync(
                new ObserveOptionsDto { Enabled = false, Snapshot = "bad" }, null,
                _ => Task.FromResult(++mutations), CancellationToken.None));

        Assert.Null(disabled.Digest);
        Assert.Null(disabled.Snapshot);
        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
        Assert.Equal(1, mutations);
    }

    [Theory]
    [InlineData(-10, 0)]
    [InlineData(6000, 5000)]
    public void Effective_Settle_Should_Clamp_To_The_Public_Range(int requested, int expected)
        => Assert.Equal(expected, ProtocolObserveRules.EffectiveSettleMs(
            new ObserveOptionsDto { SettleMs = requested }));

    [Fact]
    public void Effective_Settle_Should_Use_The_Protocol_Default()
        => Assert.Equal(
            ProtocolObserveRules.DefaultSettleMs, ProtocolObserveRules.EffectiveSettleMs(null));

    [Fact]
    public async Task Pixel_Hash_Failure_Should_Be_Omitted_Without_Failing_Observation()
    {
        var harness = Create(new Grid());

        var observed = await harness.Service.RunObservedAsync(
            new ObserveOptionsDto { PixelHash = true, SettleMs = 0 },
            null,
            _ => Task.FromResult(1),
            CancellationToken.None);

        Assert.NotNull(observed.Digest!.RenderChanged);
        Assert.Empty(observed.Digest.RenderChanged);
    }

    [Fact]
    public async Task Pixel_Hash_Should_Use_The_First_Renderable_Descendant_Of_A_Logical_Root()
    {
        var child = new Label { AutomationId = "renderable", Text = "before" };
        var root = new Grid { AutomationId = "root", Children = { child } };
        var nodes = new MauiNodeRegistry();
        var roots = new StaticRoots(root);
        var journal = new MauiLogicalJournal();
        var service = new MauiObservationService(
            nodes,
            roots,
            journal,
            new MauiTreeService(nodes, roots),
            MauiUnavailablePlatform.Services.Journal,
            new DescendantOnlyResolver(child),
            new TextScreenshotBackend(child));

        var observed = await service.RunObservedAsync(
            new ObserveOptionsDto { PixelHash = true, SettleMs = 0 },
            null,
            _ =>
            {
                child.Text = "after";
                return Task.FromResult(1);
            },
            CancellationToken.None);

        Assert.Equal(["Grid#root"], observed.Digest!.RenderChanged);
    }

    [Fact]
    public async Task Cancellation_Before_Observation_Should_Not_Invoke_The_Mutation()
    {
        var harness = Create(new Grid());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var mutations = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => harness.Service.RunObservedAsync(
            null, null, _ => Task.FromResult(++mutations), cancellation.Token));

        Assert.Equal(0, mutations);
    }

    [Fact]
    public async Task Cancellation_After_Mutation_Start_Should_Report_Outcome_Indeterminate()
    {
        var harness = Create(new Grid());
        using var cancellation = new CancellationTokenSource();

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() =>
            harness.Service.RunObservedAsync(
                new ObserveOptionsDto { SettleMs = 100 }, null,
                _ =>
                {
                    cancellation.Cancel();
                    return Task.FromResult(1);
                },
                cancellation.Token));

        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, exception.Code);
    }

    private static Harness Create(IVisualTreeElement root)
    {
        var nodes = new MauiNodeRegistry();
        var roots = new StaticRoots(root);
        var journal = new MauiLogicalJournal();
        var tree = new MauiTreeService(nodes, roots);
        return new Harness(
            new MauiObservationService(
                nodes,
                roots,
                journal,
                tree,
                MauiUnavailablePlatform.Services.Journal,
                MauiUnavailablePlatform.Services.ViewResolver,
                MauiUnavailablePlatform.Services.Screenshot),
            nodes,
            journal);
    }

    private static NodeRef Snapshot(MauiNodeRegistry nodes, IVisualTreeElement node)
        => new(nodes.BeginSnapshot(), nodes.Record(node));

    private sealed record Harness(
        MauiObservationService Service,
        MauiNodeRegistry Nodes,
        MauiLogicalJournal Journal);

    private sealed class StaticRoots(params IVisualTreeElement[] roots) : IMauiRootsProvider
    {
        public IReadOnlyList<IVisualTreeElement> GetRoots() => roots;
    }

    private sealed class DescendantOnlyResolver(IVisualTreeElement renderable)
        : IMauiPlatformViewResolver
    {
        public ValueTask<MauiPlatformViewLease> ResolveAsync(
            IVisualTreeElement element,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!ReferenceEquals(element, renderable))
            {
                throw new InvalidOperationException("not renderable");
            }
            return ValueTask.FromResult(new MauiPlatformViewLease(
                element,
                new object(),
                new object(),
                () => true));
        }
    }

    private sealed class TextScreenshotBackend(Label label) : IMauiScreenshotBackend
    {
        public Task<ScreenshotResult> CaptureAsync(
            MauiPlatformViewLease? target,
            ScreenshotRequest request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Assert.NotNull(target);
            var bytes = Encoding.UTF8.GetBytes(label.Text ?? "");
            return Task.FromResult(new ScreenshotResult("png", 1, 1, 1, bytes));
        }
    }
}
