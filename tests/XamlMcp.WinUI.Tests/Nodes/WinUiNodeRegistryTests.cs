using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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
}
