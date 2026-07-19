using System.Windows;
using System.Windows.Controls;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Nodes;
using Xunit;

namespace XamlMcp.Wpf.Tests.Nodes;

public sealed class WpfTreeServiceTests
{
    [Fact]
    public async Task Visual_Tree_Should_Expose_Name_Text_Visibility_And_Ancestors()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var button = new Button { Name = "ok", Content = "Click" };
            var text = new TextBlock { Text = "hello", Visibility = Visibility.Hidden };
            var panel = new StackPanel { Name = "panel" };
            panel.Children.Add(button);
            panel.Children.Add(text);
            var service = NewService(panel);

            var tree = service.GetTree(new TreeRequest());
            var buttonNode = Find(tree.Roots[0], node => node.Name == "ok")!;
            var textNode = Find(tree.Roots[0], node => node.Type == nameof(TextBlock))!;
            Assert.Equal("Click", buttonNode.KeyProps!["text"]);
            Assert.Equal("hello", textNode.KeyProps!["text"]);
            Assert.Equal("false", textNode.KeyProps!["isVisible"]);

            var ancestors = service.GetAncestors(new NodeRef(tree.SnapshotId, buttonNode.NodeId));
            Assert.Equal("panel", ancestors.Ancestors[0].Name);
            return 0;
        });
    }

    [Fact]
    public async Task Logical_Tree_Should_Use_Logical_Children_And_Deduplicate_References()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var content = new Border { Name = "logicalChild" };
            var button = new Button { Name = "owner", Content = content };
            var service = NewService(button);

            var tree = service.GetTree(new TreeRequest { Scope = "logical", Depth = 2 });

            Assert.NotNull(Find(tree.Roots[0], node => node.Name == "logicalChild"));
            Assert.Equal(
                tree.TotalNodes,
                Flatten(tree.Roots).Select(node => node.NodeId).Distinct().Count());
            return 0;
        });
    }

    [Fact]
    public async Task MaxNodes_And_Depth_Should_Bound_Emission_But_Keep_Actual_ChildCount()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var panel = new StackPanel();
            for (var index = 0; index < 10; index++)
            {
                panel.Children.Add(new Border { Name = $"n{index}" });
            }
            var service = NewService(panel);

            var truncated = service.GetTree(new TreeRequest { MaxNodes = 4 });
            Assert.True(truncated.Truncated);
            Assert.Equal(4, truncated.TotalNodes);
            Assert.Equal(10, truncated.Roots[0].ChildCount);

            var shallow = service.GetTree(new TreeRequest { Depth = 0 });
            Assert.Null(shallow.Roots[0].Children);
            Assert.Equal(10, shallow.Roots[0].ChildCount);
            return 0;
        });
    }

    [Fact]
    public async Task Invalid_Tree_Arguments_Should_Return_InvalidQuery()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var service = NewService(new Border());
            foreach (var request in new[]
                     {
                         new TreeRequest { Scope = "other" },
                         new TreeRequest { MaxNodes = 0 },
                         new TreeRequest { Depth = -1 },
                         new TreeRequest { Depth = TreeRequest.MaximumDepth + 1 },
                     })
            {
                var exception = Assert.Throws<InspectorRpcException>(() => service.GetTree(request));
                Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
            }
            return 0;
        });
    }

    [Fact]
    public async Task SnapshotSubtree_Should_Use_The_Wire_Safe_Depth()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var root = NestedBorders(TreeRequest.MaximumDepth + 2);
            var result = NewService(root).SnapshotSubtree(root, maxNodes: 500);

            Assert.Equal(TreeRequest.MaximumDepth + 1, Flatten(result.Roots).Count());
            Assert.Null(Flatten(result.Roots).Last().Children);
            return 0;
        });
    }

    private static Border NestedBorders(int edges)
    {
        var root = new Border();
        var current = root;
        for (var index = 0; index < edges; index++)
        {
            var child = new Border();
            current.Child = child;
            current = child;
        }
        return root;
    }

    private static WpfTreeService NewService(DependencyObject root)
        => new(new WpfNodeRegistry(), new StaticRoots(root));

    private static TreeNodeDto? Find(TreeNodeDto root, Func<TreeNodeDto, bool> predicate)
        => Flatten([root]).FirstOrDefault(predicate);

    private static IEnumerable<TreeNodeDto> Flatten(IEnumerable<TreeNodeDto> roots)
    {
        var stack = new Stack<TreeNodeDto>(roots.Reverse());
        while (stack.TryPop(out var current))
        {
            yield return current;
            if (current.Children is not null)
            {
                foreach (var child in current.Children.Reverse()) stack.Push(child);
            }
        }
    }

    private sealed class StaticRoots(params DependencyObject[] roots) : IWpfRootsProvider
    {
        public IReadOnlyList<DependencyObject> GetRoots() => roots;
    }
}
