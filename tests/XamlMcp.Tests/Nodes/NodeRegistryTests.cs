using System.Runtime.CompilerServices;
using Avalonia.Controls;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Tests.Compat;
using Xunit;

namespace XamlMcp.Tests.Nodes;

public class NodeRegistryTests
{
    private const long JavaScriptMaximumSafeInteger = 9_007_199_254_740_991;

    [Fact]
    public void BeginSnapshot_Should_Start_In_A_Positive_Namespace_And_Increment()
    {
        var registry = new NodeRegistry();
        Assert.True(registry.CurrentSnapshotId > 0);

        var first = registry.BeginSnapshot();
        Assert.True(first > 0);
        Assert.Equal(first, registry.CurrentSnapshotId);

        var second = registry.BeginSnapshot();
        Assert.Equal(first + 1, second);
        Assert.Equal(second, registry.CurrentSnapshotId);
    }

    [Fact]
    public void Snapshot_Namespace_Should_Reserve_Increment_Headroom_Inside_JavaScript_Safe_Integers()
    {
        const long maximumInitialSnapshotId = JavaScriptMaximumSafeInteger - int.MaxValue;

        var registry = new XamlMcp.Agent.Hosting.NodeRegistry<object>(maximumInitialSnapshotId);
        Assert.Equal(maximumInitialSnapshotId + 1, registry.BeginSnapshot());
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new XamlMcp.Agent.Hosting.NodeRegistry<object>(maximumInitialSnapshotId + 1));
    }

    [Fact]
    public async Task Recording_A_Node_Should_Give_A_Stable_Id_Across_Snapshots()
    {
        var registry = new NodeRegistry();
        await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var snapshot1 = registry.BeginSnapshot();
            var id1 = registry.Record(button);
            Assert.Same(button, registry.Resolve(new NodeRef(snapshot1, id1)));

            var snapshot2 = registry.BeginSnapshot();
            var id2 = registry.Record(button);
            Assert.Equal(id1, id2);
            Assert.Same(button, registry.Resolve(new NodeRef(snapshot2, id2)));
            return 0;
        });
    }

    [Fact]
    public async Task Resolving_With_A_Retained_SnapshotId_Should_Return_The_Node()
    {
        var registry = new NodeRegistry();
        await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var snapshot1 = registry.BeginSnapshot();
            var id = registry.Record(button);
            registry.BeginSnapshot();

            Assert.Same(button, registry.Resolve(new NodeRef(snapshot1, id)));
            return 0;
        });
    }

    [Fact]
    public async Task Resolving_A_Collected_Node_Should_Throw_Stale_Node()
    {
        var registry = new NodeRegistry();
        var snapshotId = registry.BeginSnapshot();
        var nodeId = await HeadlessFixture.Dispatch(() => RecordDetachedButton(registry));

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var ex = Assert.Throws<InspectorRpcException>(() => registry.Resolve(new NodeRef(snapshotId, nodeId)));
        Assert.Equal(InspectorErrorCode.StaleNode, ex.Code);
    }

    [Fact]
    public async Task Resolving_A_Retained_Recycled_ContentControl_Should_Throw_StaleNode()
    {
        var registry = new NodeRegistry();

        var exception = await HeadlessFixture.Dispatch(() =>
        {
            var root = new Panel();
            var item = new ListBoxItem { Content = "before" };
            root.Children.Add(item);
            var snapshot = registry.BeginSnapshot();
            var id = registry.Record(item);
            registry.BeginSnapshot();
            item.Content = "after";

            return Assert.Throws<InspectorRpcException>(
                () => registry.Resolve(new NodeRef(snapshot, id)));
        });

        Assert.Equal(InspectorErrorCode.StaleNode, exception.Code);
    }

    [Fact]
    public async Task Resolving_A_Retained_Recycled_TreeViewItem_Should_Throw_StaleNode()
    {
        var registry = new NodeRegistry();

        var exception = await HeadlessFixture.Dispatch(() =>
        {
            var root = new Panel();
            var item = new TreeViewItem { Header = "before" };
            root.Children.Add(item);
            var snapshot = registry.BeginSnapshot();
            var id = registry.Record(item);
            registry.BeginSnapshot();
            item.Header = "after";

            return Assert.Throws<InspectorRpcException>(
                () => registry.Resolve(new NodeRef(snapshot, id)));
        });

        Assert.Equal(InspectorErrorCode.StaleNode, exception.Code);
    }

    [Fact]
    public async Task Resolving_A_Retained_Button_After_Content_Changes_Should_Succeed()
    {
        var registry = new NodeRegistry();

        await HeadlessFixture.Dispatch(() =>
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
    public void Resolving_An_Unknown_NodeId_Should_Throw_Stale_Node()
    {
        var registry = new NodeRegistry();
        var snapshotId = registry.BeginSnapshot();

        var ex = Assert.Throws<InspectorRpcException>(() => registry.Resolve(new NodeRef(snapshotId, 999)));
        Assert.Equal(InspectorErrorCode.StaleNode, ex.Code);
    }

    [Fact]
    public async Task Recording_Before_BeginSnapshot_Should_Throw_InvalidOperationException()
    {
        var registry = new NodeRegistry();
        var button = await HeadlessFixture.Dispatch(() => new Button());

        Assert.Throws<InvalidOperationException>(() => registry.Record(button));
    }

    // Not inlined so the JIT does not extend the Button local's lifetime past this call,
    // which would keep it reachable through the caller's stack frame during GC.Collect().
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RecordDetachedButton(NodeRegistry registry)
    {
        var button = new Button();
        return registry.Record(button);
    }
}
