using System.Runtime.CompilerServices;
using Avalonia.Controls;
using AvaloniaAiInspector.Agent.Nodes;
using AvaloniaAiInspector.Protocol;
using AvaloniaAiInspector.Protocol.JsonRpc;
using AvaloniaAiInspector.Tests.Compat;
using Xunit;

namespace AvaloniaAiInspector.Tests.Nodes;

public class NodeRegistryTests
{
    [Fact]
    public void BeginSnapshot_Should_Start_At_One_And_Increment()
    {
        var registry = new NodeRegistry();
        Assert.Equal(0, registry.CurrentSnapshotId);

        var first = registry.BeginSnapshot();
        Assert.Equal(1, first);
        Assert.Equal(1, registry.CurrentSnapshotId);

        var second = registry.BeginSnapshot();
        Assert.Equal(2, second);
        Assert.Equal(2, registry.CurrentSnapshotId);
    }

    [Fact]
    public async Task Recording_A_Node_Should_Give_A_Stable_Id_Across_Snapshots()
    {
        var registry = new NodeRegistry();
        var button = await HeadlessFixture.Dispatch(() => new Button());

        var snapshot1 = registry.BeginSnapshot();
        var id1 = registry.Record(button);
        Assert.Same(button, registry.Resolve(new NodeRef(snapshot1, id1)));

        var snapshot2 = registry.BeginSnapshot();
        var id2 = registry.Record(button);
        Assert.Equal(id1, id2);
        Assert.Same(button, registry.Resolve(new NodeRef(snapshot2, id2)));
    }

    [Fact]
    public async Task Resolving_With_An_Old_SnapshotId_Should_Throw_Stale_Snapshot()
    {
        var registry = new NodeRegistry();
        var button = await HeadlessFixture.Dispatch(() => new Button());

        var snapshot1 = registry.BeginSnapshot();
        var id = registry.Record(button);
        registry.BeginSnapshot();

        var ex = Assert.Throws<InspectorRpcException>(() => registry.Resolve(new NodeRef(snapshot1, id)));
        Assert.Equal(InspectorErrorCode.StaleSnapshot, ex.Code);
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
