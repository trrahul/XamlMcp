using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Tests.Nodes;

public sealed class HostingNodeRegistryTests
{
    [Fact]
    public void BeginSnapshot_Should_Increment_From_Injected_Seed()
    {
        var registry = new NodeRegistry<TestNode>(4_000);

        Assert.Equal(4_001, registry.BeginSnapshot());
        Assert.Equal(4_002, registry.BeginSnapshot());
    }

    [Fact]
    public void Exact_Reference_From_Another_Namespace_Should_Be_Stale()
    {
        var oldRegistry = new NodeRegistry<TestNode>(4_000);
        var oldSnapshot = oldRegistry.BeginSnapshot();
        var oldNodeId = oldRegistry.Record(new TestNode());
        var replacementRegistry = new NodeRegistry<TestNode>(8_000);
        replacementRegistry.BeginSnapshot();
        replacementRegistry.Record(new TestNode());

        var exception = Assert.Throws<InspectorRpcException>(
            () => replacementRegistry.Resolve(new NodeRef(oldSnapshot, oldNodeId)));

        Assert.Equal(InspectorErrorCode.StaleSnapshot, exception.Code);
    }

    private sealed class TestNode;
}
