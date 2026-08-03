using Microsoft.Maui;
using XamlMcp.Maui.Nodes;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Maui.Tests;

public sealed class MauiNodeRegistryTests
{
    [Fact]
    public void Recording_Before_A_Snapshot_Should_Be_Rejected()
    {
        var registry = new MauiNodeRegistry();

        var exception = Assert.Throws<InvalidOperationException>(() => registry.Record(new FakeNode()));

        Assert.Contains(nameof(MauiNodeRegistry.BeginSnapshot), exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Recording_The_Same_Object_Across_Snapshots_Should_Keep_Its_Node_Id()
    {
        var registry = new MauiNodeRegistry();
        var node = new FakeNode();

        registry.BeginSnapshot();
        var first = registry.Record(node);
        registry.BeginSnapshot();
        var second = registry.Record(node);

        Assert.Equal(first, second);
    }

    [Fact]
    public void Resolving_A_Retained_Previous_Snapshot_Should_Return_The_Node()
    {
        var registry = new MauiNodeRegistry();
        var firstSnapshot = registry.BeginSnapshot();
        var node = new FakeNode();
        var id = registry.Record(node);
        registry.BeginSnapshot();

        Assert.Same(node, registry.Resolve(new NodeRef(firstSnapshot, id)));
    }

    [Fact]
    public void Resolving_An_Unrecorded_Current_Id_Should_Return_Stale_Node()
    {
        var registry = new MauiNodeRegistry();
        var snapshot = registry.BeginSnapshot();

        var exception = Assert.Throws<InspectorRpcException>(
            () => registry.Resolve(new NodeRef(snapshot, 42)));

        Assert.Equal(InspectorErrorCode.StaleNode, exception.Code);
    }

    [Fact]
    public void Resolving_A_Detached_Node_From_A_Retained_Snapshot_Should_Return_Stale_Node()
    {
        var registry = new MauiNodeRegistry();
        var root = new FakeNode();
        var node = new FakeNode { Parent = root };
        var snapshot = registry.BeginSnapshot();
        var id = registry.Record(node);
        registry.BeginSnapshot();
        node.Parent = null;

        var exception = Assert.Throws<InspectorRpcException>(
            () => registry.Resolve(new NodeRef(snapshot, id)));

        Assert.Equal(InspectorErrorCode.StaleNode, exception.Code);
    }

    private sealed class FakeNode : IVisualTreeElement
    {
        public IVisualTreeElement? Parent { get; set; }

        public IReadOnlyList<IVisualTreeElement> GetVisualChildren() => [];
        public IVisualTreeElement? GetVisualParent() => Parent;
    }
}
