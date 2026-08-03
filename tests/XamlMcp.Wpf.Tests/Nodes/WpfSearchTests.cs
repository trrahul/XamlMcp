using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Automation;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Nodes;
using Xunit;

namespace XamlMcp.Wpf.Tests.Nodes;

public sealed class WpfSearchTests
{
    [Fact]
    public async Task Search_Should_And_Combine_Criteria_Page_And_Mint_New_Snapshots()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var panel = new StackPanel();
            var ok = new Button { Name = "ok", Content = "Hello" };
            AutomationProperties.SetAutomationId(ok, "save-button");
            panel.Children.Add(ok);
            panel.Children.Add(new Button { Name = "cancel", Content = "Cancel" });
            panel.Children.Add(new TextBlock { Text = "hello world" });
            var service = new WpfTreeService(new WpfNodeRegistry(), new StaticRoots(panel));

            var combined = service.Search(new SearchRequest
            {
                Type = "button",
                TypeMatch = "exact",
                Text = "HELLO",
            });
            Assert.Single(combined.Matches);
            Assert.Equal("ok", combined.Matches[0].Name);
            Assert.Null(combined.Matches[0].Children);

            var automation = service.Search(new SearchRequest { AutomationId = "save-button" });
            Assert.Equal("save-button", Assert.Single(automation.Matches).KeyProps!["automationId"]);

            var page = service.Search(new SearchRequest
            {
                Type = "Button",
                Offset = 1,
                MaxResults = 1,
            });
            Assert.Equal(2, page.TotalMatches);
            Assert.Single(page.Matches);
            Assert.Equal("cancel", page.Matches[0].Name);
            Assert.True(page.SnapshotId > combined.SnapshotId);
            return 0;
        });
    }

    [Fact]
    public async Task Search_Should_Expose_Named_Hyperlink_Content_Elements()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var hyperlink = new Hyperlink(new Run("Invoke")) { Name = "contentLink" };
            var text = new TextBlock();
            text.Inlines.Add(hyperlink);
            var service = new WpfTreeService(new WpfNodeRegistry(), new StaticRoots(text));

            var result = service.Search(new SearchRequest { Name = "contentLink" });

            var match = Assert.Single(result.Matches);
            Assert.Equal(nameof(Hyperlink), match.Type);
            Assert.Equal("contentLink", match.Name);
            return 0;
        });
    }

    [Fact]
    public async Task Search_Should_Match_Headered_Items_Control_Text()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var item = new TreeViewItem { Name = "treeItem", Header = "Tree item 000" };
            var service = new WpfTreeService(new WpfNodeRegistry(), new StaticRoots(item));

            var result = service.Search(new SearchRequest
            {
                Type = nameof(TreeViewItem),
                TypeMatch = "exact",
                Text = "tree item 000",
            });

            Assert.Equal("treeItem", Assert.Single(result.Matches).Name);
            return 0;
        });
    }

    [Fact]
    public async Task Unsupported_Class_Predicates_Should_Fail_Before_Root_Traversal_Or_Snapshot()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var roots = new CountingRoots(new Border());
            var registry = new WpfNodeRegistry();
            var initialSnapshotId = registry.CurrentSnapshotId;
            var service = new WpfTreeService(registry, roots);

            foreach (var request in new[]
                     {
                         new SearchRequest { StyleClass = "primary" },
                         new SearchRequest { PseudoClass = "pressed" },
                     })
            {
                var exception = Assert.Throws<InspectorRpcException>(() => service.Search(request));
                Assert.Equal(InspectorErrorCode.UnsupportedCapability, exception.Code);
            }

            Assert.Equal(0, roots.Calls);
            Assert.Equal(initialSnapshotId, registry.CurrentSnapshotId);
            return 0;
        });
    }

    [Fact]
    public async Task Invalid_Search_Arguments_Should_Return_InvalidQuery()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var service = new WpfTreeService(new WpfNodeRegistry(), new StaticRoots(new Border()));
            foreach (var request in new[]
                     {
                         new SearchRequest(),
                         new SearchRequest { Type = "Border", TypeMatch = "fuzzy" },
                         new SearchRequest { Type = "Border", Offset = -1 },
                         new SearchRequest { Type = "Border", MaxResults = -1 },
                     })
            {
                var exception = Assert.Throws<InspectorRpcException>(() => service.Search(request));
                Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
            }
            return 0;
        });
    }

    private sealed class StaticRoots(params DependencyObject[] roots) : IWpfRootsProvider
    {
        public IReadOnlyList<DependencyObject> GetRoots() => roots;
    }

    private sealed class CountingRoots(params DependencyObject[] roots) : IWpfRootsProvider
    {
        public int Calls { get; private set; }
        public IReadOnlyList<DependencyObject> GetRoots()
        {
            Calls++;
            return roots;
        }
    }
}
