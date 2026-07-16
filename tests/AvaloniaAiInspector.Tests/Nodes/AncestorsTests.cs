using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaAiInspector.Agent.Nodes;
using AvaloniaAiInspector.Protocol;
using AvaloniaAiInspector.Protocol.JsonRpc;
using AvaloniaAiInspector.Tests.Compat;
using Xunit;

namespace AvaloniaAiInspector.Tests.Nodes;

public class AncestorsTests
{
    [Fact]
    public async Task GetAncestors_Should_Return_Chain_Nearest_First_Up_To_Root()
    {
        var registry = new NodeRegistry();

        var service = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Name = "ok" };
            var panel = new StackPanel { Name = "panel", Children = { button } };
            var window = new Window { Content = panel };
            window.Show();

            return new TreeService(registry, new ListRootsProvider(window));
        });

        var tree = await HeadlessFixture.Dispatch(() => service.GetTree(new TreeRequest()));
        var buttonNode = FindNode(tree.Roots[0], n => n.Name == "ok");
        Assert.NotNull(buttonNode);

        var ancestors = await HeadlessFixture.Dispatch(
            () => service.GetAncestors(new NodeRef(tree.SnapshotId, buttonNode!.NodeId)));

        // Not asserting the exact last entry: on the 12.x line every TopLevel is nested inside
        // an internal Avalonia.Controls.TopLevelHost ("serves as the visual root for
        // PresentationSource"), so the true GetVisualParent root sits one node above the
        // Window itself there, but not on 11.x. The Window is present in the chain either way.
        Assert.True(ancestors.Ancestors.Count >= 2);
        Assert.Equal("panel", ancestors.Ancestors[0].Name);
        Assert.Contains(ancestors.Ancestors, a => a.Type == nameof(Window));
    }

    [Fact]
    public async Task GetAncestors_Should_Report_Real_ChildCount_And_No_Children()
    {
        var registry = new NodeRegistry();

        var service = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Name = "ok" };
            var sibling = new TextBlock();
            var panel = new StackPanel { Name = "panel", Children = { button, sibling } };
            var window = new Window { Content = panel };
            window.Show();

            return new TreeService(registry, new ListRootsProvider(window));
        });

        var tree = await HeadlessFixture.Dispatch(() => service.GetTree(new TreeRequest()));
        var buttonNode = FindNode(tree.Roots[0], n => n.Name == "ok");

        var ancestors = await HeadlessFixture.Dispatch(
            () => service.GetAncestors(new NodeRef(tree.SnapshotId, buttonNode!.NodeId)));

        var panelAncestor = ancestors.Ancestors[0];
        Assert.Equal("panel", panelAncestor.Name);
        Assert.Equal(2, panelAncestor.ChildCount);
        Assert.Null(panelAncestor.Children);
    }

    [Fact]
    public async Task GetAncestors_Should_Not_Advance_The_Snapshot_And_Ids_Should_Resolve_In_It()
    {
        var registry = new NodeRegistry();

        var service = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Name = "ok" };
            var panel = new StackPanel { Children = { button } };
            var window = new Window { Content = panel };
            window.Show();

            return new TreeService(registry, new ListRootsProvider(window));
        });

        var tree = await HeadlessFixture.Dispatch(() => service.GetTree(new TreeRequest()));
        var buttonNode = FindNode(tree.Roots[0], n => n.Name == "ok");

        var ancestors = await HeadlessFixture.Dispatch(
            () => service.GetAncestors(new NodeRef(tree.SnapshotId, buttonNode!.NodeId)));

        Assert.Equal(tree.SnapshotId, ancestors.SnapshotId);
        Assert.Equal(tree.SnapshotId, registry.CurrentSnapshotId);

        // Every returned ancestor id must resolve under the very same snapshot id - no
        // exception means BeginSnapshot was not called on the way to building the chain.
        await HeadlessFixture.Dispatch(() =>
        {
            foreach (var ancestor in ancestors.Ancestors)
            {
                registry.Resolve(new NodeRef(ancestors.SnapshotId, ancestor.NodeId));
            }

            return true;
        });
    }

    [Fact]
    public async Task GetAncestors_For_The_Root_TopLevel_Should_Terminate_At_The_True_Visual_Root()
    {
        var registry = new NodeRegistry();

        var service = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window();
            window.Show();

            return new TreeService(registry, new ListRootsProvider(window));
        });

        var tree = await HeadlessFixture.Dispatch(() => service.GetTree(new TreeRequest()));
        var windowNode = tree.Roots[0];

        var ancestors = await HeadlessFixture.Dispatch(
            () => service.GetAncestors(new NodeRef(tree.SnapshotId, windowNode.NodeId)));

        // 11.x: Window.GetVisualParent() is null - the chain is empty. 12.x: Window is nested
        // inside an internal Avalonia.Controls.TopLevelHost that itself has no further visual
        // parent, so the chain is exactly that one wrapper. Either way it must terminate rather
        // than loop or throw.
        if (HeadlessFixture.LoadedAvaloniaVersion.Major >= 12)
        {
            Assert.Single(ancestors.Ancestors);
        }
        else
        {
            Assert.Empty(ancestors.Ancestors);
        }
    }

    [Fact]
    public async Task GetAncestors_For_A_NonVisual_AvaloniaObject_Should_Return_Empty()
    {
        var registry = new NodeRegistry();
        var service = new TreeService(registry, new ListRootsProvider());

        // Build the ref and resolve it in the same dispatch: the brush has no other reference
        // holding it alive, so splitting this across two dispatches risks GC collecting it (and
        // the registry's weak reference with it) before GetAncestors gets to run.
        var ancestors = await HeadlessFixture.Dispatch(() =>
        {
            var snapshotId = registry.BeginSnapshot();
            var brush = new SolidColorBrush(Colors.Red);
            var nodeId = registry.Record(brush);

            return service.GetAncestors(new NodeRef(snapshotId, nodeId));
        });

        Assert.Empty(ancestors.Ancestors);
    }

    [Fact]
    public async Task GetAncestors_With_Stale_Snapshot_Should_Throw_StaleSnapshot()
    {
        var registry = new NodeRegistry();

        var service = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Name = "ok" };
            var window = new Window { Content = button };
            window.Show();

            return new TreeService(registry, new ListRootsProvider(window));
        });

        var first = await HeadlessFixture.Dispatch(() => service.GetTree(new TreeRequest()));
        var buttonNode = FindNode(first.Roots[0], n => n.Name == "ok");
        var staleRef = new NodeRef(first.SnapshotId, buttonNode!.NodeId);

        // A second GetTree call begins a new snapshot, invalidating the first.
        await HeadlessFixture.Dispatch(() => service.GetTree(new TreeRequest()));

        var ex = await Assert.ThrowsAsync<InspectorRpcException>(
            () => HeadlessFixture.Dispatch(() => service.GetAncestors(staleRef)));

        Assert.Equal(InspectorErrorCode.StaleSnapshot, ex.Code);
    }

    private static TreeNodeDto? FindNode(TreeNodeDto node, Func<TreeNodeDto, bool> predicate)
    {
        if (predicate(node))
        {
            return node;
        }

        if (node.Children is null)
        {
            return null;
        }

        foreach (var child in node.Children)
        {
            if (FindNode(child, predicate) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private sealed class ListRootsProvider(params TopLevel[] roots) : IRootsProvider
    {
        public IReadOnlyList<TopLevel> GetRoots() => roots;
    }
}
