using XamlMcp.Agent.Hosting;
using Xunit;

namespace XamlMcp.Tests.Hosting;

public sealed class TreeFingerprintTests
{
    private sealed record Facts(string Path, string Type, string? Name);

    private sealed class FakeNode(string? name = null)
    {
        public string? Name { get; } = name;
        public List<FakeNode> Children { get; } = [];
    }

    private static readonly Func<FakeNode, string?> GetName = node => node.Name;
    private static readonly Func<FakeNode, IReadOnlyList<FakeNode>> GetChildren = node => node.Children;
    private static readonly Func<FakeNode, string, string, string?, Facts> CreateFacts =
        (_, path, type, name) => new Facts(path, type, name);

    [Fact]
    public void Capture_Should_Use_Named_Segments_For_Named_Nodes()
    {
        var child = new FakeNode("status");
        var root = new FakeNode("root");
        root.Children.Add(child);

        var (facts, truncated) = TreeFingerprint.Capture([root], GetName, GetChildren, CreateFacts);

        Assert.Equal("/FakeNode#root", facts[root].Path);
        Assert.Equal("/FakeNode#root/FakeNode#status", facts[child].Path);
        Assert.False(truncated);
    }

    [Fact]
    public void Capture_Should_Use_Sibling_Index_Segments_For_Unnamed_Nodes()
    {
        var first = new FakeNode();
        var second = new FakeNode();
        var root = new FakeNode("root");
        root.Children.Add(first);
        root.Children.Add(second);

        var (facts, _) = TreeFingerprint.Capture([root], GetName, GetChildren, CreateFacts);

        Assert.Equal("/FakeNode#root/FakeNode[0]", facts[first].Path);
        Assert.Equal("/FakeNode#root/FakeNode[1]", facts[second].Path);
    }

    [Fact]
    public void Capture_Should_Record_A_Root_Level_Sibling_Index()
    {
        var firstRoot = new FakeNode();
        var secondRoot = new FakeNode();

        var (facts, _) = TreeFingerprint.Capture(
            [firstRoot, secondRoot], GetName, GetChildren, CreateFacts);

        Assert.Equal("/FakeNode[0]", facts[firstRoot].Path);
        Assert.Equal("/FakeNode[1]", facts[secondRoot].Path);
    }

    [Fact]
    public void Capture_Should_Visit_A_Cyclic_Node_Only_Once()
    {
        var cycle = new FakeNode();
        cycle.Children.Add(cycle);

        var (facts, _) = TreeFingerprint.Capture([cycle], GetName, GetChildren, CreateFacts);

        Assert.Single(facts);
    }

    [Fact]
    public void Capture_Should_Mark_An_Over_Cap_Tree_Truncated()
    {
        var root = new FakeNode();
        for (var i = 0; i < TreeFingerprint.MaxNodes + 5; i++)
        {
            root.Children.Add(new FakeNode());
        }

        var (facts, truncated) = TreeFingerprint.Capture([root], GetName, GetChildren, CreateFacts);

        Assert.True(truncated);
        Assert.Equal(TreeFingerprint.MaxNodes, facts.Count);
    }

    [Fact]
    public void Capture_Should_Walk_A_Deep_Chain_Without_Using_The_Clr_Call_Stack()
    {
        const int depth = TreeFingerprint.MaxNodes + 1;
        var root = new FakeNode();
        var current = root;
        for (var i = 1; i < depth; i++)
        {
            var child = new FakeNode();
            current.Children.Add(child);
            current = child;
        }

        var (facts, truncated) = TreeFingerprint.Capture(
            [root], GetName, GetChildren,
            static (_, _, _, _) => new Facts("", "", null));

        Assert.Equal(TreeFingerprint.MaxNodes, facts.Count);
        Assert.True(truncated);
    }
}
