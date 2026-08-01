using System.Runtime.CompilerServices;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Tests.Hosting;

public sealed class NodeRegistryTests
{
    private class FakeNode
    {
    }

    private sealed class FakeDerivedNode : FakeNode
    {
    }

    [Fact]
    public void Recording_A_Node_Should_Give_A_Stable_Id_Across_Snapshots()
    {
        var registry = new NodeRegistry<FakeNode>();
        var node = new FakeNode();

        var snapshot1 = registry.BeginSnapshot();
        var id1 = registry.Record(node);
        Assert.Same(node, registry.Resolve(new NodeRef(snapshot1, id1)));

        var snapshot2 = registry.BeginSnapshot();
        var id2 = registry.Record(node);
        Assert.Equal(id1, id2);
        Assert.Same(node, registry.Resolve(new NodeRef(snapshot2, id2)));
    }

    [Fact]
    public void Resolving_From_The_Previous_Three_Snapshots_Should_Succeed()
    {
        var registry = new NodeRegistry<FakeNode>();
        var node = new FakeNode();

        var snapshot1 = registry.BeginSnapshot();
        var id = registry.Record(node);
        registry.BeginSnapshot();
        registry.BeginSnapshot();
        registry.BeginSnapshot();

        Assert.Same(node, registry.Resolve(new NodeRef(snapshot1, id)));
    }

    [Fact]
    public void Resolving_From_An_Evicted_Fifth_Snapshot_Should_Throw_StaleSnapshot()
    {
        var registry = new NodeRegistry<FakeNode>();
        var node = new FakeNode();

        var snapshot1 = registry.BeginSnapshot();
        var id = registry.Record(node);
        registry.BeginSnapshot();
        registry.BeginSnapshot();
        registry.BeginSnapshot();
        registry.BeginSnapshot();

        var ex = Assert.Throws<InspectorRpcException>(() => registry.Resolve(new NodeRef(snapshot1, id)));
        Assert.Equal(InspectorErrorCode.StaleSnapshot, ex.Code);
    }

    [Fact]
    public void Resolving_A_Collected_Node_From_A_Retained_Snapshot_Should_Throw_StaleNode()
    {
        var registry = new NodeRegistry<FakeNode>();
        var snapshotId = registry.BeginSnapshot();
        var nodeId = RecordDetached(registry);
        registry.BeginSnapshot();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var ex = Assert.Throws<InspectorRpcException>(() => registry.Resolve(new NodeRef(snapshotId, nodeId)));
        Assert.Equal(InspectorErrorCode.StaleNode, ex.Code);
    }

    [Fact]
    public void Resolving_A_Retained_Node_Should_Validate_Its_Recorded_Metadata()
    {
        var registry = new ValidatingRegistry();
        var node = new FakeNode();

        var snapshotId = registry.BeginSnapshot();
        var nodeId = registry.Record(node);
        registry.BeginSnapshot();
        registry.IsNodeValid = false;

        var ex = Assert.Throws<InspectorRpcException>(() => registry.Resolve(new NodeRef(snapshotId, nodeId)));

        Assert.Equal(InspectorErrorCode.StaleNode, ex.Code);
        Assert.Equal(node, registry.LastValidatedNode);
        Assert.Equal("recorded", registry.LastValidatedMetadata);
    }

    [Fact]
    public void Registry_Operations_Should_Invoke_The_Access_Hook()
    {
        var registry = new ValidatingRegistry();
        var node = new FakeNode();

        var snapshotId = registry.BeginSnapshot();
        var nodeId = registry.Record(node);
        registry.Resolve(new NodeRef(snapshotId, nodeId));

        Assert.Equal(3, registry.AccessChecks);
    }

    [Fact]
    public void Resolving_A_Collected_Node_Should_Throw_StaleNode()
    {
        var registry = new NodeRegistry<FakeNode>();
        var snapshotId = registry.BeginSnapshot();
        var nodeId = RecordDetached(registry);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var ex = Assert.Throws<InspectorRpcException>(() => registry.Resolve(new NodeRef(snapshotId, nodeId)));
        Assert.Equal(InspectorErrorCode.StaleNode, ex.Code);
    }

    [Fact]
    public void Resolving_An_Unknown_NodeId_Should_Throw_StaleNode()
    {
        var registry = new NodeRegistry<FakeNode>();
        var snapshotId = registry.BeginSnapshot();

        var ex = Assert.Throws<InspectorRpcException>(() => registry.Resolve(new NodeRef(snapshotId, 999)));
        Assert.Equal(InspectorErrorCode.StaleNode, ex.Code);
    }

    [Fact]
    public void Recording_Before_BeginSnapshot_Should_Throw_InvalidOperationException()
    {
        var registry = new NodeRegistry<FakeNode>();

        var ex = Assert.Throws<InvalidOperationException>(() => registry.Record(new FakeNode()));
        Assert.Contains(nameof(NodeRegistry<FakeNode>.BeginSnapshot), ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Recording_A_Null_Node_Should_Throw_ArgumentNullException()
    {
        var registry = new NodeRegistry<FakeNode>();
        registry.BeginSnapshot();

        Assert.Throws<ArgumentNullException>(() => registry.Record(null!));
    }

    [Fact]
    public void Resolve_Of_The_Wrong_Derived_Type_Should_Throw_StaleNode_Naming_The_Type()
    {
        var registry = new NodeRegistry<FakeNode>();
        var snapshot = registry.BeginSnapshot();
        var id = registry.Record(new FakeNode());

        var ex = Assert.Throws<InspectorRpcException>(
            () => registry.Resolve<FakeDerivedNode>(new NodeRef(snapshot, id)));

        Assert.Equal(InspectorErrorCode.StaleNode, ex.Code);
        Assert.Contains(nameof(FakeDerivedNode), ex.Message, StringComparison.Ordinal);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RecordDetached(NodeRegistry<FakeNode> registry)
    {
        var node = new FakeNode();
        return registry.Record(node);
    }

    private sealed class ValidatingRegistry : NodeRegistry<FakeNode>
    {
        public bool IsNodeValid { get; set; } = true;

        public int AccessChecks { get; private set; }

        public FakeNode? LastValidatedNode { get; private set; }

        public object? LastValidatedMetadata { get; private set; }

        protected override void VerifyAccess() => AccessChecks++;

        protected override object? CaptureMetadata(FakeNode node) => "recorded";

        protected override bool IsValid(FakeNode node, object? metadata)
        {
            LastValidatedNode = node;
            LastValidatedMetadata = metadata;
            return IsNodeValid;
        }
    }
}
