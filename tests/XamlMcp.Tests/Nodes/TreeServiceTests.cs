using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Tests.Compat;
using Xunit;

namespace XamlMcp.Tests.Nodes;

public class TreeServiceTests
{
    [Fact]
    public async Task GetTree_With_Semantic_Profile_Should_Keep_Named_Control_And_Report_Omissions()
    {
        var service = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Content = new Border { Child = new Button { Name = "save" } } };
            window.Show();
            return new TreeService(new NodeRegistry(), new ListRootsProvider(window));
        });

        var result = await HeadlessFixture.Dispatch(() => service.GetTree(new TreeRequest
        {
            Scope = "logical",
            Profile = "semantic",
        }));

        Assert.Equal("semantic", result.Profile);
        Assert.True(result.OmittedNodes > 0);
        Assert.NotNull(FindNode(Assert.Single(result.Roots), node => node.Name == "save"));
    }

    [Fact]
    public async Task GetTree_With_Unknown_Profile_Should_Error_Invalid_Query()
    {
        var service = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window();
            window.Show();
            return new TreeService(new NodeRegistry(), new ListRootsProvider(window));
        });

        var exception = await HeadlessFixture.Dispatch(() => Assert.Throws<InspectorRpcException>(
            () => service.GetTree(new TreeRequest { Profile = "tiny" })));

        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
    }

    [Fact]
    public async Task GetTree_Should_Report_A_Window_With_Its_Children_And_New_SnapshotId()
    {
        var registry = new NodeRegistry();

        var service = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Name = "ok", Content = "Click" };
            var textBlock = new TextBlock { Text = "hello" };
            var window = new Window { Content = new StackPanel { Children = { button, textBlock } } };
            window.Show();

            return new TreeService(registry, new ListRootsProvider(window));
        });

        var first = await HeadlessFixture.Dispatch(() => service.GetTree(new TreeRequest()));

        Assert.Single(first.Roots);
        Assert.Equal(nameof(Window), first.Roots[0].Type);

        var buttonNode = FindNode(first.Roots[0], n => n.Name == "ok");
        Assert.NotNull(buttonNode);

        var textNode = FindNode(first.Roots[0], n => n.KeyProps is not null && n.KeyProps.TryGetValue("text", out var t) && t == "hello");
        Assert.NotNull(textNode);

        var second = await HeadlessFixture.Dispatch(() => service.GetTree(new TreeRequest()));
        Assert.True(second.SnapshotId > first.SnapshotId);
    }

    [Fact]
    public async Task GetTree_With_MaxNodes_Should_Truncate_But_Keep_ChildCount()
    {
        var registry = new NodeRegistry();

        var service = await HeadlessFixture.Dispatch(() =>
        {
            var panel = new StackPanel();
            for (var i = 0; i < 10; i++)
            {
                panel.Children.Add(new Border());
            }

            var window = new Window { Content = panel };
            window.Show();

            return new TreeService(registry, new ListRootsProvider(window));
        });

        // Unbounded walk first, purely to locate the panel node - avoids any assumption about
        // how many template-wrapper nodes sit between the window and its content.
        var full = await HeadlessFixture.Dispatch(() => service.GetTree(new TreeRequest()));
        var panelNode = FindNode(full.Roots[0], n => n.ChildCount == 10);
        Assert.NotNull(panelNode);

        var scoped = await HeadlessFixture.Dispatch(() => service.GetTree(new TreeRequest
        {
            Root = new NodeRef(full.SnapshotId, panelNode!.NodeId),
            MaxNodes = 5,
        }));

        Assert.True(scoped.Truncated);
        var scopedPanel = scoped.Roots[0];
        Assert.Equal(10, scopedPanel.ChildCount);
        Assert.NotNull(scopedPanel.Children);
        Assert.True(scopedPanel.Children!.Count < 10);
    }

    [Fact]
    public async Task GetTree_With_A_NonPositive_MaxNodes_Should_Error_Invalid_Query()
    {
        var registry = new NodeRegistry();

        var service = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Content = new Button() };
            window.Show();

            return new TreeService(registry, new ListRootsProvider(window));
        });

        var ex = await HeadlessFixture.Dispatch(() => Assert.Throws<InspectorRpcException>(
            () => service.GetTree(new TreeRequest { MaxNodes = 0 })));

        Assert.Equal(InspectorErrorCode.InvalidQuery, ex.Code);
    }

    [Fact]
    public async Task GetTree_With_A_Negative_Depth_Should_Error_Invalid_Query()
    {
        var registry = new NodeRegistry();

        var service = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Content = new Button() };
            window.Show();

            return new TreeService(registry, new ListRootsProvider(window));
        });

        var ex = await HeadlessFixture.Dispatch(() => Assert.Throws<InspectorRpcException>(
            () => service.GetTree(new TreeRequest { Depth = -1 })));

        Assert.Equal(InspectorErrorCode.InvalidQuery, ex.Code);
    }

    [Fact]
    public async Task GetTree_Above_The_Wire_Safe_Depth_Should_Error_Invalid_Query()
    {
        var registry = new NodeRegistry();
        var service = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Content = new Button() };
            window.Show();
            return new TreeService(registry, new ListRootsProvider(window));
        });

        var ex = await HeadlessFixture.Dispatch(() => Assert.Throws<InspectorRpcException>(
            () => service.GetTree(new TreeRequest { Depth = TreeRequest.MaximumDepth + 1 })));

        Assert.Equal(InspectorErrorCode.InvalidQuery, ex.Code);
    }

    [Fact]
    public async Task SnapshotSubtree_Should_Use_The_Wire_Safe_Depth()
    {
        var registry = new NodeRegistry();
        var (service, root) = await HeadlessFixture.Dispatch(() =>
        {
            var root = NestedBorders(TreeRequest.MaximumDepth + 2);
            var window = new Window { Content = root };
            window.Show();
            return (new TreeService(registry, new ListRootsProvider(window)), root);
        });

        var result = await HeadlessFixture.Dispatch(() => service.SnapshotSubtree(root, maxNodes: 500));

        Assert.Equal(TreeRequest.MaximumDepth + 1, Flatten(result.Roots).Count());
        Assert.Null(Flatten(result.Roots).Last().Children);
    }

    [Fact]
    public async Task A_Long_Text_Value_Should_Be_Truncated_In_KeyProps()
    {
        var registry = new NodeRegistry();
        var longText = new string('a', 1000);
        var needleBeyondTruncation = new string('b', 10) + longText[260..280];

        var service = await HeadlessFixture.Dispatch(() =>
        {
            // Plant a substring that only occurs past the 256-char truncation point, so a search
            // hit on it proves ExtractText (used by search) stays untruncated even though
            // KeyProps trims what is displayed.
            var text = longText[..500] + needleBeyondTruncation + longText[500..];
            var textBlock = new TextBlock { Text = text };
            var window = new Window { Content = textBlock };
            window.Show();

            return new TreeService(registry, new ListRootsProvider(window));
        });

        var result = await HeadlessFixture.Dispatch(() => service.GetTree(new TreeRequest()));
        var textNode = FindNode(result.Roots[0], n => n.KeyProps is not null && n.KeyProps.ContainsKey("text"));
        Assert.NotNull(textNode);
        var displayed = textNode!.KeyProps!["text"];
        Assert.Equal(257, displayed.Length);
        Assert.EndsWith("…", displayed);

        var search = await HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { Text = needleBeyondTruncation }));
        Assert.Equal(1, search.TotalMatches);
    }

    [Fact]
    public async Task Truncating_Text_At_A_Surrogate_Pair_Boundary_Should_Not_Split_The_Pair()
    {
        var registry = new NodeRegistry();

        var service = await HeadlessFixture.Dispatch(() =>
        {
            // An astral-plane char (2 UTF-16 units) straddling the 256-char display cap: a raw
            // index cut would keep only its high surrogate, serializing as mojibake.
            var textBlock = new TextBlock { Text = new string('a', 255) + "\U0001F600" + new string('b', 100) };
            var window = new Window { Content = textBlock };
            window.Show();

            return new TreeService(registry, new ListRootsProvider(window));
        });

        var result = await HeadlessFixture.Dispatch(() => service.GetTree(new TreeRequest()));
        var textNode = FindNode(result.Roots[0], n => n.KeyProps is not null && n.KeyProps.ContainsKey("text"));
        var displayed = textNode!.KeyProps!["text"];

        // Exactly one unit of back-off: the 255 chars before the pair survive, then the ellipsis.
        Assert.Equal(new string('a', 255) + "…", displayed);

        for (var i = 0; i < displayed.Length; i++)
        {
            if (char.IsHighSurrogate(displayed[i]))
            {
                Assert.True(
                    i + 1 < displayed.Length && char.IsLowSurrogate(displayed[i + 1]),
                    $"unpaired high surrogate at index {i} of the displayed text");
                i++;
            }
            else
            {
                Assert.False(char.IsLowSurrogate(displayed[i]), $"orphan low surrogate at index {i}");
            }
        }
    }

    [Fact]
    public async Task GetTree_With_RootRef_Should_Scope_To_That_Subtree()
    {
        var registry = new NodeRegistry();

        var service = await HeadlessFixture.Dispatch(() =>
        {
            var panel = new StackPanel { Children = { new Button { Name = "a" }, new Button { Name = "b" } } };
            var window = new Window { Content = panel };
            window.Show();

            return new TreeService(registry, new ListRootsProvider(window));
        });

        var first = await HeadlessFixture.Dispatch(() => service.GetTree(new TreeRequest()));
        var panelNode = FindNode(first.Roots[0], n => n.ChildCount == 2);
        Assert.NotNull(panelNode);

        var second = await HeadlessFixture.Dispatch(() => service.GetTree(new TreeRequest
        {
            Root = new NodeRef(first.SnapshotId, panelNode!.NodeId),
        }));

        Assert.Single(second.Roots);
        var scopedRoot = second.Roots[0];
        Assert.Equal(panelNode.NodeId, scopedRoot.NodeId);
        Assert.Equal(2, scopedRoot.ChildCount);
        Assert.NotNull(scopedRoot.Children);
        Assert.Equal(2, scopedRoot.Children!.Count);
    }

    [Fact]
    public async Task GetTree_Logical_Scope_Should_Walk_Logical_Children()
    {
        var registry = new NodeRegistry();

        var service = await HeadlessFixture.Dispatch(() =>
        {
            var inner = new Border { Name = "inner" };
            var button = new Button { Content = inner };
            var window = new Window { Content = button };
            window.Show();
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            return new TreeService(registry, new ListRootsProvider(window));
        });

        var visual = await HeadlessFixture.Dispatch(() => service.GetTree(new TreeRequest()));
        var buttonNode = FindNode(visual.Roots[0], n => n.Type == nameof(Button));
        Assert.NotNull(buttonNode);

        var logical = await HeadlessFixture.Dispatch(() => service.GetTree(new TreeRequest
        {
            Scope = "logical",
            Root = new NodeRef(visual.SnapshotId, buttonNode!.NodeId),
            Depth = 1,
        }));

        var root = logical.Roots[0];
        Assert.NotNull(root.Children);
        Assert.Single(root.Children!);
        Assert.Equal("inner", root.Children![0].Name);
    }

    [Fact]
    public async Task GetTree_Should_Include_An_Open_Popup_As_A_Root()
    {
        var registry = new NodeRegistry();
        using var popupRegistry = new PopupRegistry();

        var window = await HeadlessFixture.Dispatch(() =>
        {
            var target = new Button();
            var popup = new Popup { PlacementTarget = target, Child = new Border() };
            var window = new Window { Content = new Panel { Children = { target, popup } } };
            window.Show();

            popup.IsOpen = true;
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            return window;
        });

        // Headless popups (no native popup window in this platform) are hosted on an overlay
        // layer of their own placement target's top-level, so with no windows reported by the
        // lifetime, the union side of DesktopRootsProvider is the only way the window can
        // surface as a root at all. The assembly shares one UI thread across every test, so an
        // unrelated, concurrently-running test's popup may also be open; assert containment and
        // occurrence-count of *this* window rather than the total root count.
        var withoutWindows = new DesktopRootsProvider(popupRegistry, () => Array.Empty<TopLevel>());
        var (windowId, withoutWindowsResult) = await HeadlessFixture.Dispatch(() =>
        {
            var result = new TreeService(registry, withoutWindows).GetTree(new TreeRequest());
            return (registry.Record(window), result);
        });
        Assert.Single(withoutWindowsResult.Roots, r => r.NodeId == windowId);

        // The windows source now also reports the same top-level the popup lives on - this
        // exercises the dedup side: the union must not double-count it.
        var withWindow = new DesktopRootsProvider(popupRegistry, () => new[] { window });
        var withWindowResult = await HeadlessFixture.Dispatch(
            () => new TreeService(registry, withWindow).GetTree(new TreeRequest()));
        Assert.Single(withWindowResult.Roots, r => r.NodeId == windowId);
    }

    private static TreeNodeDto? FindNode(TreeNodeDto node, Func<TreeNodeDto, bool> predicate)
    {
        if (predicate(node))
        {
            return node;
        }

        if (node.Children is null)
        {
            return null;
        }

        foreach (var child in node.Children)
        {
            if (FindNode(child, predicate) is { } found)
            {
                return found;
            }
        }

        return null;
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

    private static IEnumerable<TreeNodeDto> Flatten(IEnumerable<TreeNodeDto> roots)
    {
        var stack = new Stack<TreeNodeDto>(roots.Reverse());
        while (stack.TryPop(out var current))
        {
            yield return current;
            if (current.Children is not null)
            {
                foreach (var child in current.Children.Reverse())
                {
                    stack.Push(child);
                }
            }
        }
    }

}
