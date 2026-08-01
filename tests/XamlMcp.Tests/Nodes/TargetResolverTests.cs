using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Tests.Nodes;

public sealed class TargetResolverTests
{
    [Fact]
    public void Locator_Should_Resolve_A_Unique_Match_And_Honor_Within_And_Nth()
    {
        var first = new FakeNode("Button", "first", "save", "Save", ["primary"]);
        var second = new FakeNode("Button", "second", "save", "Save", ["primary"]);
        var panel = new FakeNode("Panel", "panel", null, null, [], [first, second]);
        var other = new FakeNode("Button", "other", "save", "Save", ["primary"]);
        var registry = new NodeRegistry<FakeNode>();
        var resolver = CreateResolver(registry, [panel, other]);

        var reference = resolver.Resolve(new TargetDto
        {
            AutomationId = "save",
            Within = new TargetDto { Name = "panel" },
            Nth = 1,
        });

        Assert.Same(second, registry.Resolve(reference));
    }

    [Fact]
    public void Locator_Should_Return_Typed_Ambiguity_With_Bounded_Candidates()
    {
        var matches = Enumerable.Range(0, 12)
            .Select(index => new FakeNode("Button", $"button{index}", null, "Save", ["primary"]))
            .ToArray();
        var resolver = CreateResolver(new NodeRegistry<FakeNode>(), matches);

        var exception = Assert.Throws<InspectorRpcException>(() =>
            resolver.Resolve(new TargetDto { Type = "Button", Text = "save" }));

        Assert.Equal(InspectorErrorCode.AmbiguousTarget, exception.Code);
        var details = Assert.IsType<AmbiguousTargetDetails>(exception.Details);
        Assert.Equal(12, details.TotalMatches);
        Assert.Equal(TargetResolver<FakeNode>.MaximumCandidates, details.Candidates.Count);
        Assert.All(details.Candidates, candidate => Assert.Equal("Button", candidate.Type));
    }

    private static TargetResolver<FakeNode> CreateResolver(
        NodeRegistry<FakeNode> registry,
        IReadOnlyList<FakeNode> roots)
        => new(
            registry,
            () => roots,
            node => node.Children,
            node => new TargetNodeInfo(
                node.Type, node.Name, node.AutomationId, node.Text, node.Classes));

    private sealed record FakeNode(
        string Type,
        string? Name,
        string? AutomationId,
        string? Text,
        IReadOnlyList<string> Classes,
        IReadOnlyList<FakeNode>? ChildNodes = null)
    {
        public IReadOnlyList<FakeNode> Children { get; } = ChildNodes ?? [];
    }
}
