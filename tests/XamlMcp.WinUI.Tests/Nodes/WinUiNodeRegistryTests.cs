using Microsoft.UI.Xaml.Controls;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Nodes;
using Xunit;

namespace XamlMcp.WinUI.Tests.Nodes;

public sealed class WinUiNodeRegistryTests
{
    [Fact]
    public async Task Resolve_Should_Require_The_Current_Snapshot_And_A_Live_XamlRoot()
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
                var snapshot = nodes.BeginSnapshot();
                var nodeId = nodes.Record(child);
                Assert.Same(child, nodes.Resolve(new NodeRef(snapshot, nodeId)));

                var next = nodes.BeginSnapshot();
                var stale = Assert.Throws<InspectorRpcException>(
                    () => nodes.Resolve(new NodeRef(snapshot, nodeId)));
                Assert.Equal(InspectorErrorCode.StaleSnapshot, stale.Code);

                var currentId = nodes.Record(child);
                var unloaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                child.Unloaded += (_, _) => unloaded.TrySetResult();
                root.Children.Remove(child);
                await unloaded.Task.WaitAsync(TimeSpan.FromSeconds(2));
                var detached = Assert.Throws<InspectorRpcException>(
                    () => nodes.Resolve(new NodeRef(next, currentId)));
                Assert.Equal(InspectorErrorCode.StaleNode, detached.Code);
            }
            finally
            {
                root.Children.Remove(child);
            }
            return true;
        });
    }
}
