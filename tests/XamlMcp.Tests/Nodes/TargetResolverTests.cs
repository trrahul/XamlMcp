using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Tests.Nodes;

public sealed class TargetResolverTests
{
    [Fact]
    public void ProbeLocator_Should_Return_Zero_Matches_Without_Throwing()
    {
        var resolver = CreateResolver(new NodeRegistry<FakeNode>(),
        [
            new FakeNode("Button", "cancel", null, "Cancel", []),
        ]);

        var result = resolver.ProbeLocator(new TargetDto { Name = "save" });

        Assert.Null(result.Node);
        Assert.Null(result.Reference);
        Assert.Equal(0, result.TotalMatches);
        Assert.Empty(result.Candidates);
    }

    [Fact]
    public void ProbeLocator_Should_Return_A_Unique_Match_And_Reference()
    {
        var match = new FakeNode("Button", "save", null, "Save", []);
        var registry = new NodeRegistry<FakeNode>();
        var snapshot = registry.BeginSnapshot();
        var resolver = CreateResolver(registry, [match]);

        var result = resolver.ProbeLocator(new TargetDto { Name = "save" });

        Assert.Same(match, result.Node);
        Assert.Equal(new NodeRef(snapshot, 1), result.Reference);
        Assert.Equal(1, result.TotalMatches);
        Assert.Empty(result.Candidates);
    }

    [Fact]
    public void Resolve_Should_Create_The_First_Snapshot_In_A_Randomized_Namespace()
    {
        var match = new FakeNode("Button", "save", null, "Save", []);
        var registry = new NodeRegistry<FakeNode>();
        var initialNamespace = registry.CurrentSnapshotId;
        var resolver = CreateResolver(registry, [match]);

        var reference = resolver.Resolve(new TargetDto { Name = "save" });

        Assert.Equal(initialNamespace + 1, reference.SnapshotId);
        Assert.Equal(1, reference.NodeId);
        Assert.Same(match, registry.Resolve(reference));
    }

    [Fact]
    public void ProbeLocator_Should_Report_All_Matches_For_An_Indexed_Match()
    {
        var first = new FakeNode("Button", "save", null, null, []);
        var second = new FakeNode("Button", "save", null, null, []);
        var registry = new NodeRegistry<FakeNode>();
        registry.BeginSnapshot();
        var resolver = CreateResolver(registry, [first, second]);

        var result = resolver.ProbeLocator(new TargetDto { Name = "save", Nth = 0 });

        Assert.Same(first, result.Node);
        Assert.NotNull(result.Reference);
        Assert.Equal(2, result.TotalMatches);
    }

    [Fact]
    public void ProbeLocator_Should_Honor_A_Scoped_Locator()
    {
        var scoped = new FakeNode("Button", "save", null, null, []);
        var panel = new FakeNode("Panel", "panel", null, null, [], [scoped]);
        var outside = new FakeNode("Button", "save", null, null, []);
        var resolver = CreateResolver(new NodeRegistry<FakeNode>(), [panel, outside]);

        var result = resolver.ProbeLocator(new TargetDto
        {
            Name = "save",
            Within = new TargetDto { Name = "panel" },
        });

        Assert.Same(scoped, result.Node);
        Assert.Equal(1, result.TotalMatches);
    }

    [Fact]
    public void ProbeLocator_Should_Distinguish_An_Absent_Scope_From_An_Ambiguous_Scope()
    {
        var resolver = CreateResolver(new NodeRegistry<FakeNode>(),
        [
            new FakeNode("Panel", "duplicate", null, null, []),
            new FakeNode("Panel", "duplicate", null, null, []),
        ]);

        var absent = resolver.ProbeLocator(new TargetDto
        {
            Name = "save",
            Within = new TargetDto { Name = "missing" },
        });
        var ambiguous = resolver.ProbeLocator(new TargetDto
        {
            Name = "save",
            Within = new TargetDto { Name = "duplicate" },
        });

        Assert.Equal(0, absent.TotalMatches);
        Assert.Equal(2, ambiguous.TotalMatches);
        Assert.Equal(2, ambiguous.Candidates.Count);
    }

    [Fact]
    public void Probe_Should_Observe_A_Strongly_Retained_Detached_Exact_Node_As_Absent()
    {
        var registry = new NodeRegistry<FakeNode>();
        var detached = new FakeNode("Button", "target", null, null, []);
        var roots = new List<FakeNode> { detached };
        var snapshot = registry.BeginSnapshot();
        var reference = new NodeRef(snapshot, registry.Record(detached));
        var resolver = new TargetResolver<FakeNode>(
            registry,
            () => roots,
            node => node.Children,
            Describe);
        roots.Clear();

        var result = resolver.Probe(new TargetDto
        {
            SnapshotId = reference.SnapshotId,
            NodeId = reference.NodeId,
        });

        Assert.Null(result.Node);
        Assert.Null(result.Reference);
        Assert.Equal(0, result.TotalMatches);
        GC.KeepAlive(detached);
    }

    [Fact]
    public void ProbeLocator_Should_Observe_A_Stale_Exact_Scope_As_No_Match()
    {
        var registry = new NodeRegistry<FakeNode>();
        var scope = new FakeNode("Panel", "scope", null, null, []);
        var snapshot = registry.BeginSnapshot();
        var scopeRef = new NodeRef(snapshot, registry.Record(scope));
        for (var index = 0; index < 4; index++) registry.BeginSnapshot();
        var resolver = CreateResolver(registry, [scope]);

        var result = resolver.ProbeLocator(new TargetDto
        {
            Name = "save",
            Within = new TargetDto { SnapshotId = scopeRef.SnapshotId, NodeId = scopeRef.NodeId },
        });

        Assert.Equal(0, result.TotalMatches);
    }

    [Fact]
    public void ProbeLocator_Should_Not_Create_A_Snapshot_When_Ambiguity_Candidates_Are_Deferred()
    {
        var registry = new NodeRegistry<FakeNode>();
        var snapshot = registry.BeginSnapshot();
        var retained = new FakeNode("TextBlock", "retained", null, null, []);
        var retainedRef = new NodeRef(snapshot, registry.Record(retained));
        var resolver = CreateResolver(registry,
        [
            new FakeNode("Button", "save", null, null, []),
            new FakeNode("Button", "save", null, null, []),
        ]);

        for (var index = 0; index < 100; index++)
        {
            var result = resolver.ProbeLocator(new TargetDto { Name = "save" }, includeCandidates: false);
            Assert.Empty(result.Candidates);
        }

        Assert.Equal(snapshot, registry.CurrentSnapshotId);
        Assert.Same(retained, registry.Resolve(retainedRef));
    }

    [Fact]
    public void ProbeLocator_Should_Return_Bounded_Ambiguity_Without_Throwing()
    {
        var oversizedText = new string('t', 300);
        var matches = Enumerable.Range(0, 12)
            .Select(index => new FakeNode(
                "Button",
                $"button{index}",
                null,
                oversizedText,
                Enumerable.Repeat(new string('c', 200), 12).ToArray()))
            .ToArray();
        var resolver = CreateResolver(new NodeRegistry<FakeNode>(), matches);

        var result = resolver.ProbeLocator(new TargetDto { Type = "Button" });

        Assert.Null(result.Node);
        Assert.Null(result.Reference);
        Assert.Equal(12, result.TotalMatches);
        Assert.Equal(TargetResolver<FakeNode>.MaximumCandidates, result.Candidates.Count);
        Assert.All(result.Candidates, candidate =>
        {
            Assert.True(candidate.Text!.Length <= TargetResolver<FakeNode>.MaximumCandidateStringLength);
            Assert.True(candidate.StyleClasses.Count <= TargetResolver<FakeNode>.MaximumCandidateStyleClasses);
            Assert.All(candidate.StyleClasses, value =>
                Assert.True(value.Length <= TargetResolver<FakeNode>.MaximumCandidateStyleClassLength));
        });
    }

    [Fact]
    public void ProbeLocator_Should_Share_The_Traversal_Budget_With_Its_Scope()
    {
        var scopedChildren = Enumerable.Range(0, 10_000)
            .Select(index => new FakeNode("TextBlock", $"child{index}", null, null, []))
            .ToArray();
        var scope = new FakeNode("Panel", "scope", null, null, [], scopedChildren);
        var resolver = CreateResolver(new NodeRegistry<FakeNode>(), [scope]);

        var exception = Assert.Throws<InspectorRpcException>(() => resolver.ProbeLocator(new TargetDto
        {
            Name = "missing",
            Within = new TargetDto { Name = "scope", Nth = 0 },
        }));

        Assert.Equal(InspectorErrorCode.TooLarge, exception.Code);
    }

    [Fact]
    public void ProbeLocator_Should_Reject_A_Malformed_Locator()
    {
        var resolver = CreateResolver(new NodeRegistry<FakeNode>(), []);

        var exception = Assert.Throws<InspectorRpcException>(() => resolver.ProbeLocator(new TargetDto()));

        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
    }

    [Fact]
    public void Locator_Should_Resolve_A_Unique_Match_And_Honor_Within_And_Nth()
    {
        var first = new FakeNode("Button", "first", "save", "Save", ["primary"]);
        var second = new FakeNode("Button", "second", "save", "Save", ["primary"]);
        var panel = new FakeNode("Panel", "panel", null, null, [], [first, second]);
        var other = new FakeNode("Button", "other", "save", "Save", ["primary"]);
        var registry = new NodeRegistry<FakeNode>();
        var snapshot = registry.BeginSnapshot();
        var resolver = CreateResolver(registry, [panel, other]);

        var reference = resolver.Resolve(new TargetDto
        {
            AutomationId = "save",
            Within = new TargetDto { Name = "panel" },
            Nth = 1,
        });

        Assert.Same(second, registry.Resolve(reference));
        Assert.Equal(snapshot, registry.CurrentSnapshotId);
    }

    [Fact]
    public void Indexed_Locator_Should_Resolve_The_Requested_Match()
    {
        var match = new FakeNode("Button", "save", null, null, []);
        var poison = new FakeNode("Panel", "poison", null, null, []);
        var registry = new NodeRegistry<FakeNode>();
        registry.BeginSnapshot();
        var resolver = new TargetResolver<FakeNode>(
            registry,
            () => new PoisonTailList(match, poison),
            node => node == poison
                ? throw new InvalidOperationException("traversal continued after nth")
                : node.Children,
            Describe);

        var reference = resolver.Resolve(new TargetDto { Name = "save", Nth = 0 });

        Assert.Same(match, registry.Resolve(reference));
    }

    [Fact]
    public void Locator_Should_Reject_Traversal_Above_The_Budget()
    {
        FakeNode? root = null;
        for (var index = 10_001; index >= 0; index--)
        {
            root = new FakeNode("Panel", $"node{index}", null, null, [],
                root is null ? [] : [root]);
        }
        var resolver = CreateResolver(new NodeRegistry<FakeNode>(), [root!]);

        var exception = Assert.Throws<InspectorRpcException>(() =>
            resolver.Resolve(new TargetDto { Name = "missing" }));

        Assert.Equal(InspectorErrorCode.TooLarge, exception.Code);
    }

    [Fact]
    public void Nested_Locators_Should_Share_One_Traversal_Budget()
    {
        var scopedChildren = Enumerable.Range(0, 10_000)
            .Select(index => new FakeNode("TextBlock", $"child{index}", null, null, []))
            .ToArray();
        var scope = new FakeNode("Panel", "scope", null, null, [], scopedChildren);
        var resolver = CreateResolver(new NodeRegistry<FakeNode>(), [scope]);

        var exception = Assert.Throws<InspectorRpcException>(() => resolver.Resolve(new TargetDto
        {
            Name = "missing",
            Within = new TargetDto { Name = "scope", Nth = 0 },
        }));

        Assert.Equal(InspectorErrorCode.TooLarge, exception.Code);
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

    [Fact]
    public void Ambiguity_Candidates_Should_Bound_Fields_And_Include_The_Nearest_Named_Ancestor()
    {
        var oversizedClass = new string('c', 300);
        var surrogateAtBoundary = new string('t', 255) + "🙂tail";
        var children = Enumerable.Range(0, 12)
            .Select(index => new FakeNode(
                "Button",
                $"button{index}",
                null,
                surrogateAtBoundary,
                Enumerable.Repeat(oversizedClass, 20).ToArray()))
            .ToArray();
        var panel = new FakeNode("Panel", "settingsPanel", "settings", null, [], children);
        var resolver = CreateResolver(new NodeRegistry<FakeNode>(), [panel]);

        var exception = Assert.Throws<InspectorRpcException>(() =>
            resolver.Resolve(new TargetDto { Type = "Button" }));

        var details = Assert.IsType<AmbiguousTargetDetails>(exception.Details);
        Assert.All(details.Candidates, candidate =>
        {
            Assert.True(candidate.Text!.Length <= 256);
            Assert.False(char.IsSurrogate(candidate.Text[^1]));
            Assert.True(candidate.StyleClasses.Count <= 8);
            Assert.All(candidate.StyleClasses, value => Assert.True(value.Length <= 128));
            Assert.Equal("Panel", candidate.NearestNamedAncestor!.Type);
            Assert.Equal("settingsPanel", candidate.NearestNamedAncestor.Name);
            Assert.Equal("settings", candidate.NearestNamedAncestor.AutomationId);
        });
    }

    [Fact]
    public void Scoped_Ambiguity_Should_Use_The_Within_Node_As_The_Nearest_Named_Ancestor()
    {
        var panel = new FakeNode("Panel", "settingsPanel", "settings", null, [],
        [
            new FakeNode("Button", "first", null, null, []),
            new FakeNode("Button", "second", null, null, []),
        ]);
        var resolver = CreateResolver(new NodeRegistry<FakeNode>(), [panel]);

        var exception = Assert.Throws<InspectorRpcException>(() => resolver.Resolve(new TargetDto
        {
            Type = "Button",
            Within = new TargetDto { Name = "settingsPanel" },
        }));

        var details = Assert.IsType<AmbiguousTargetDetails>(exception.Details);
        Assert.All(details.Candidates, candidate =>
        {
            Assert.Equal("Panel", candidate.NearestNamedAncestor!.Type);
            Assert.Equal("settingsPanel", candidate.NearestNamedAncestor.Name);
            Assert.Equal("settings", candidate.NearestNamedAncestor.AutomationId);
        });
    }

    private static TargetResolver<FakeNode> CreateResolver(
        NodeRegistry<FakeNode> registry,
        IReadOnlyList<FakeNode> roots)
        => new(
            registry,
            () => roots,
            node => node.Children,
            Describe);

    private static TargetNodeInfo Describe(FakeNode node)
        => new(node.Type, node.Name, node.AutomationId, node.Text, node.Classes);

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

    private sealed class PoisonTailList(FakeNode first, FakeNode poison) : IReadOnlyList<FakeNode>
    {
        public int Count => 2;

        public FakeNode this[int index] => index switch
        {
            0 => first,
            1 => throw new InvalidOperationException($"eagerly inspected {poison.Name}"),
            _ => throw new ArgumentOutOfRangeException(nameof(index)),
        };

        public IEnumerator<FakeNode> GetEnumerator()
        {
            yield return this[0];
            yield return this[1];
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
