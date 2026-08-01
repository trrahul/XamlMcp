using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Runtime.CompilerServices;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Nodes;
using Xunit;

namespace XamlMcp.WinUI.Tests.Nodes;

public sealed class WinUiNodeRegistryTests
{
    [Fact]
    public async Task Resolve_Should_Retain_Historical_Nodes_While_Their_WinUi_Metadata_Is_Valid()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var child = new Border { Name = "registryChild" };
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            child.Loaded += (_, _) => loaded.TrySetResult();
            root.Children.Add(child);
            try
            {
                await loaded.Task.WaitAsync(TimeSpan.FromSeconds(2));
                var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
                Assert.IsAssignableFrom<NodeRegistry<DependencyObject>>(nodes);
                var snapshot = nodes.BeginSnapshot();
                var nodeId = nodes.Record(child);
                Assert.Same(child, nodes.Resolve(new NodeRef(snapshot, nodeId)));

                var next = nodes.BeginSnapshot();
                Assert.Same(child, nodes.Resolve(new NodeRef(snapshot, nodeId)));

                var currentId = nodes.Record(child);
                var unloaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                child.Unloaded += (_, _) => unloaded.TrySetResult();
                root.Children.Remove(child);
                await unloaded.Task.WaitAsync(TimeSpan.FromSeconds(2));
                var detached = Assert.Throws<InspectorRpcException>(
                    () => nodes.Resolve(new NodeRef(next, currentId)));
                Assert.Equal(InspectorErrorCode.StaleNode, detached.Code);

                var detachedHistorical = Assert.Throws<InspectorRpcException>(
                    () => nodes.Resolve(new NodeRef(snapshot, nodeId)));
                Assert.Equal(InspectorErrorCode.StaleNode, detachedHistorical.Code);
            }
            finally
            {
                root.Children.Remove(child);
            }
            return true;
        });
    }

    [Fact]
    public async Task Resolve_Should_Report_StaleSnapshot_After_The_Four_Snapshot_Window_Is_Evicted()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var child = Assert.IsType<Grid>(window.Content);
            var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
            var first = nodes.BeginSnapshot();
            var nodeId = nodes.Record(child);
            nodes.BeginSnapshot();
            nodes.BeginSnapshot();
            nodes.BeginSnapshot();
            nodes.BeginSnapshot();

            var stale = Assert.Throws<InspectorRpcException>(
                () => nodes.Resolve(new NodeRef(first, nodeId)));

            Assert.Equal(InspectorErrorCode.StaleSnapshot, stale.Code);
            return true;
        });
    }

    [Fact]
    public async Task Resolve_Should_Report_StaleNode_After_A_SelectorItem_Is_Recycled()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var item = new ComboBoxItem { Content = "before" };
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            item.Loaded += (_, _) => loaded.TrySetResult();
            root.Children.Add(item);
            try
            {
                await loaded.Task.WaitAsync(TimeSpan.FromSeconds(2));
                var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
                var snapshot = nodes.BeginSnapshot();
                var nodeId = nodes.Record(item);
                nodes.BeginSnapshot();
                item.Content = "after";

                var stale = Assert.Throws<InspectorRpcException>(
                    () => nodes.Resolve(new NodeRef(snapshot, nodeId)));
                Assert.Equal(InspectorErrorCode.StaleNode, stale.Code);
            }
            finally
            {
                root.Children.Remove(item);
            }
            return true;
        });
    }

    [Fact]
    public async Task Resolve_Should_Report_StaleNode_After_The_Node_Moves_To_Another_XamlRoot()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var firstRoot = Assert.IsType<Grid>(window.Content);
            var secondRoot = new Grid { Width = 160, Height = 120 };
            var secondWindow = new Window { Content = secondRoot };
            var secondLoaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            secondRoot.Loaded += (_, _) => secondLoaded.TrySetResult();
            secondWindow.Activate();
            await secondLoaded.Task.WaitAsync(TimeSpan.FromSeconds(2));

            var child = new Border();
            var childLoaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            child.Loaded += (_, _) => childLoaded.TrySetResult();
            firstRoot.Children.Add(child);
            try
            {
                await childLoaded.Task.WaitAsync(TimeSpan.FromSeconds(2));
                var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
                var snapshot = nodes.BeginSnapshot();
                var nodeId = nodes.Record(child);
                nodes.BeginSnapshot();

                firstRoot.Children.Remove(child);
                secondRoot.Children.Add(child);

                var stale = Assert.Throws<InspectorRpcException>(
                    () => nodes.Resolve(new NodeRef(snapshot, nodeId)));
                Assert.Equal(InspectorErrorCode.StaleNode, stale.Code);
            }
            finally
            {
                firstRoot.Children.Remove(child);
                secondRoot.Children.Remove(child);
                secondWindow.Close();
            }
            return true;
        });
    }

    [Fact]
    public async Task Resolve_Should_Report_StaleNode_For_A_Collected_Historical_Entry()
    {
        var state = await WinUiDispatcherFixture.Shared.InvokeAsync(
            window => RecordThenDetach(window));

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(state.Node.TryGetTarget(out _));

        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            _ = window;
            var stale = Assert.Throws<InspectorRpcException>(
                () => state.Registry.Resolve(new NodeRef(state.Snapshot, state.NodeId)));
            Assert.Equal(InspectorErrorCode.StaleNode, stale.Code);
            return true;
        });
    }

    [Fact]
    public async Task Validation_Should_Reject_A_Node_When_The_Owning_DispatcherQueue_Differs()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var root = Assert.IsType<Grid>(window.Content);

            Assert.False(WinUiNodeRegistry.MatchesRecordedContext(
                root,
                root.XamlRoot,
                root,
                null!));
            return true;
        });
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static CollectedState RecordThenDetach(Window window)
    {
        var root = Assert.IsType<Grid>(window.Content);
        var child = new Border();
        root.Children.Add(child);
        var registry = new WinUiNodeRegistry(window.DispatcherQueue);
        var snapshot = registry.BeginSnapshot();
        var nodeId = registry.Record(child);
        registry.BeginSnapshot();
        root.Children.Remove(child);
        return new CollectedState(
            registry,
            snapshot,
            nodeId,
            new WeakReference<Border>(child));
    }

    private sealed record CollectedState(
        WinUiNodeRegistry Registry,
        long Snapshot,
        int NodeId,
        WeakReference<Border> Node);
}
