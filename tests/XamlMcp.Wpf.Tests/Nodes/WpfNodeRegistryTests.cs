using System.Runtime.CompilerServices;
using System.Windows.Controls;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Nodes;
using Xunit;

namespace XamlMcp.Wpf.Tests.Nodes;

public sealed class WpfNodeRegistryTests
{
    [Fact]
    public async Task Node_Ids_Should_Be_Stable_While_Recent_Snapshots_Retain_Old_Refs()
    {
        await using var fixture = new WpfStaFixture();
        var registry = new WpfNodeRegistry();
        await fixture.InvokeAsync(() =>
        {
            var button = new Button();
            var firstSnapshot = registry.BeginSnapshot();
            var firstId = registry.Record(button);
            Assert.Same(button, registry.Resolve(new NodeRef(firstSnapshot, firstId)));

            var secondSnapshot = registry.BeginSnapshot();
            var secondId = registry.Record(button);
            Assert.Equal(firstId, secondId);
            Assert.Same(button, registry.Resolve<Button>(new NodeRef(secondSnapshot, secondId)));

            Assert.Same(button, registry.Resolve(new NodeRef(firstSnapshot, firstId)));
            return 0;
        });
    }

    [Fact]
    public async Task Collected_And_Unknown_Nodes_Should_Report_StaleNode()
    {
        await using var fixture = new WpfStaFixture();
        var registry = new WpfNodeRegistry();
        var snapshot = registry.BeginSnapshot();
        var nodeId = await fixture.InvokeAsync(() => RecordDetached(registry));

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        await fixture.InvokeAsync(() =>
        {
            var collected = Assert.Throws<InspectorRpcException>(() =>
                registry.Resolve(new NodeRef(snapshot, nodeId)));
            Assert.Equal(InspectorErrorCode.StaleNode, collected.Code);

            var unknown = Assert.Throws<InspectorRpcException>(() =>
                registry.Resolve(new NodeRef(snapshot, int.MaxValue)));
            Assert.Equal(InspectorErrorCode.StaleNode, unknown.Code);
            return 0;
        });
    }

    [Fact]
    public async Task Resolve_Of_The_Wrong_Expected_Type_Should_Report_StaleNode()
    {
        await using var fixture = new WpfStaFixture();
        var registry = new WpfNodeRegistry();
        await fixture.InvokeAsync(() =>
        {
            var snapshot = registry.BeginSnapshot();
            var id = registry.Record(new Border());

            var exception = Assert.Throws<InspectorRpcException>(() =>
                registry.Resolve<Button>(new NodeRef(snapshot, id)));

            Assert.Equal(InspectorErrorCode.StaleNode, exception.Code);
            return 0;
        });
    }

    [Fact]
    public async Task Recycled_Content_And_Detached_Historical_Nodes_Should_Report_StaleNode()
    {
        await using var fixture = new WpfStaFixture();
        var registry = new WpfNodeRegistry();
        await fixture.InvokeAsync(() =>
        {
            var root = new Grid();
            var item = new ListBoxItem { Content = "before" };
            root.Children.Add(item);
            var snapshot = registry.BeginSnapshot();
            var id = registry.Record(item);
            registry.BeginSnapshot();

            item.Content = "after";
            var recycled = Assert.Throws<InspectorRpcException>(
                () => registry.Resolve(new NodeRef(snapshot, id)));
            Assert.Equal(InspectorErrorCode.StaleNode, recycled.Code);

            root.Children.Remove(item);
            var detached = Assert.Throws<InspectorRpcException>(
                () => registry.Resolve(new NodeRef(snapshot, id)));
            Assert.Equal(InspectorErrorCode.StaleNode, detached.Code);
            return 0;
        });
    }

    [Fact]
    public async Task Ordinary_Content_Changes_Should_Not_Invalidate_A_Retained_Node()
    {
        await using var fixture = new WpfStaFixture();
        var registry = new WpfNodeRegistry();
        await fixture.InvokeAsync(() =>
        {
            var button = new Button { Content = "before" };
            var snapshot = registry.BeginSnapshot();
            var id = registry.Record(button);
            registry.BeginSnapshot();
            button.Content = "after";

            Assert.Same(button, registry.Resolve(new NodeRef(snapshot, id)));
            return 0;
        });
    }

    [Fact]
    public async Task Recycled_Tree_And_DataGrid_Containers_Should_Report_StaleNode()
    {
        await using var fixture = new WpfStaFixture();
        var registry = new WpfNodeRegistry();
        await fixture.InvokeAsync(() =>
        {
            var root = new Grid();
            var treeItem = new TreeViewItem { Header = "before" };
            var row = new DataGridRow { Item = new object() };
            root.Children.Add(treeItem);
            root.Children.Add(row);
            var snapshot = registry.BeginSnapshot();
            var treeId = registry.Record(treeItem);
            var rowId = registry.Record(row);
            registry.BeginSnapshot();

            treeItem.Header = "after";
            row.Item = new object();

            Assert.Equal(
                InspectorErrorCode.StaleNode,
                Assert.Throws<InspectorRpcException>(
                    () => registry.Resolve(new NodeRef(snapshot, treeId))).Code);
            Assert.Equal(
                InspectorErrorCode.StaleNode,
                Assert.Throws<InspectorRpcException>(
                    () => registry.Resolve(new NodeRef(snapshot, rowId))).Code);
            return 0;
        });
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RecordDetached(WpfNodeRegistry registry)
    {
        var border = new Border();
        return registry.Record(border);
    }
}
