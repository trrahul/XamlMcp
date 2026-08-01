using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Automation;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Nodes;
using XamlMcp.WinUI.Windows;
using Xunit;

namespace XamlMcp.WinUI.Tests.Nodes;

public sealed class WinUiTreeServiceTests
{
    [Fact]
    public async Task Tree_Search_And_Ancestors_Should_Use_The_Bounded_Visual_Forest()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var panel = new StackPanel { Name = "treePanel" };
            var button = new Button { Name = "treeButton", Content = "Find me" };
            AutomationProperties.SetAutomationId(button, "save-button");
            panel.Children.Add(button);
            root.Children.Add(panel);
            var windows = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = windows.Register(window);
            try
            {
                var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
                var tree = new WinUiTreeService(nodes, new WinUiPopupRegistry(windows));

                var result = tree.GetTree(new TreeRequest { MaxNodes = 100 });
                var buttonRow = Flatten(result.Roots).Single(row => row.Name == "treeButton");
                Assert.Equal("Button", buttonRow.Type);
                Assert.Equal("Find me", buttonRow.KeyProps!["text"]);
                Assert.Equal("save-button", buttonRow.KeyProps["automationId"]);

                var search = tree.Search(new SearchRequest { Text = "find", MaxResults = 10 });
                var match = Assert.Single(search.Matches);
                Assert.Equal("treeButton", match.Name);
                Assert.Single(tree.Search(new SearchRequest { AutomationId = "save-button" }).Matches);
                var ancestors = tree.GetAncestors(new NodeRef(search.SnapshotId, match.NodeId));
                Assert.Equal("treePanel", ancestors.Ancestors[0].Name);

                var bounded = tree.GetTree(new TreeRequest { MaxNodes = 1 });
                Assert.True(bounded.Truncated);
                Assert.Equal(1, bounded.TotalNodes);
            }
            finally
            {
                root.Children.Remove(panel);
            }
            return true;
        });
    }

    [Fact]
    public async Task Logical_Scope_And_Disabled_Search_Predicates_Should_Fail_Before_Traversal()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var windows = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = windows.Register(window);
            var tree = new WinUiTreeService(
                new WinUiNodeRegistry(window.DispatcherQueue),
                new WinUiPopupRegistry(windows));

            var logical = Assert.Throws<InspectorRpcException>(
                () => tree.GetTree(new TreeRequest { Scope = "logical" }));
            Assert.Equal(InspectorErrorCode.UnsupportedCapability, logical.Code);
            var styleClass = Assert.Throws<InspectorRpcException>(
                () => tree.Search(new SearchRequest { StyleClass = "accent" }));
            Assert.Equal(InspectorErrorCode.UnsupportedCapability, styleClass.Code);
            return true;
        });
    }

    [Fact]
    public async Task Open_Popup_Children_Should_Appear_As_Separate_Deduplicated_Roots()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var windows = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = windows.Register(window);
            var popupChild = new Border { Name = "popupTreeRoot", Width = 20, Height = 20 };
            var popup = new Popup
            {
                XamlRoot = root.XamlRoot,
                Child = popupChild,
                IsOpen = true,
            };
            try
            {
                await Task.Yield();
                var tree = new WinUiTreeService(
                    new WinUiNodeRegistry(window.DispatcherQueue),
                    new WinUiPopupRegistry(windows));
                var result = tree.GetTree(new TreeRequest { MaxNodes = 100 });

                Assert.Single(Flatten(result.Roots), row => row.Name == "popupTreeRoot");
            }
            finally
            {
                popup.IsOpen = false;
            }
            return true;
        });
    }

    [Fact]
    public async Task Text_Extraction_Should_Cover_Public_Editable_Control_Surfaces()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(_ =>
        {
            var number = new NumberBox { Text = "12.5" };
            var suggest = new AutoSuggestBox { Text = "suggestion" };
            var combo = new ComboBox { IsEditable = true, Text = "custom choice" };

            Assert.Equal("12.5", WinUiNodeText.Extract(number));
            Assert.Equal("suggestion", WinUiNodeText.Extract(suggest));
            Assert.Equal("custom choice", WinUiNodeText.Extract(combo));
            return true;
        });
    }

    private static IEnumerable<TreeNodeDto> Flatten(IEnumerable<TreeNodeDto> roots)
    {
        foreach (var root in roots)
        {
            yield return root;
            if (root.Children is not null)
            {
                foreach (var child in Flatten(root.Children))
                {
                    yield return child;
                }
            }
        }
    }
}
