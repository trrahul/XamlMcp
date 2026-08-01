using Microsoft.Maui;
using Microsoft.Maui.Controls;
using XamlMcp.Maui.Nodes;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Maui.Tests.Nodes;

public sealed class MauiTreeServiceTests
{
    [Fact]
    public void Calling_GetTree_With_Logical_Scope_Should_Return_The_Maui_Tree()
    {
        var root = new Grid { AutomationId = "root" };
        root.Children.Add(new Label { AutomationId = "status", Text = "Ready" });
        var service = CreateService(root);

        var result = service.GetTree(new TreeRequest { Scope = "logical" });

        var rootDto = Assert.Single(result.Roots);
        Assert.Equal("Grid", rootDto.Type);
        Assert.Equal("root", rootDto.Name);
        var child = Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<TreeNodeDto>>(rootDto.Children));
        Assert.Equal("status", child.Name);
        Assert.Equal("status", child.KeyProps?["automationId"]);
        Assert.Equal("Ready", child.KeyProps?["text"]);
    }

    [Fact]
    public void Searching_By_AutomationId_Should_Match_Exactly()
    {
        var root = new Grid();
        root.Children.Add(new Label { AutomationId = "status", Text = "Ready" });

        var result = CreateService(root).Search(new SearchRequest { AutomationId = "status" });

        Assert.Equal("status", Assert.Single(result.Matches).KeyProps?["automationId"]);
    }

    [Theory]
    [InlineData("visual")]
    [InlineData("native")]
    public void Calling_GetTree_With_Nonlogical_Scope_Should_Be_Rejected_As_Unsupported(string scope)
    {
        var service = CreateService(new Grid());

        var exception = Assert.Throws<InspectorRpcException>(
            () => service.GetTree(new TreeRequest { Scope = scope }));

        Assert.Equal(InspectorErrorCode.UnsupportedCapability, exception.Code);
    }

    [Fact]
    public void Calling_GetTree_With_Excessive_Depth_Should_Be_Rejected()
    {
        var service = CreateService(new Grid());

        var exception = Assert.Throws<InspectorRpcException>(() => service.GetTree(
            new TreeRequest { Scope = "logical", Depth = TreeRequest.MaximumDepth + 1 }));

        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
    }

    [Fact]
    public void Calling_GetTree_On_A_Cycle_Should_Visit_Each_Node_Once()
    {
        var node = new CycleNode();
        node.Child = node;
        var service = CreateService(node);

        var result = service.GetTree(new TreeRequest { Scope = "logical" });

        Assert.Equal(1, result.TotalNodes);
    }

    [Fact]
    public void Searching_By_Name_And_Text_Should_Return_The_Matching_Logical_Node()
    {
        var root = new Grid();
        root.Children.Add(new Label { AutomationId = "status", Text = "Ready for inspection" });
        root.Children.Add(new Button { AutomationId = "other", Text = "Run" });
        var service = CreateService(root);

        var result = service.Search(new SearchRequest { Name = "status", Text = "inspection" });

        var match = Assert.Single(result.Matches);
        Assert.Equal("Label", match.Type);
        Assert.Equal("status", match.Name);
    }

    [Theory]
    [InlineData("Lab", "substring", 1)]
    [InlineData("label", "exact", 1)]
    [InlineData("Button", "exact", 0)]
    public void Searching_By_Type_Should_Respect_The_Match_Mode(
        string type,
        string mode,
        int expected)
    {
        var root = new Grid();
        root.Children.Add(new Label());
        var service = CreateService(root);

        var result = service.Search(new SearchRequest { Type = type, TypeMatch = mode });

        Assert.Equal(expected, result.TotalMatches);
    }

    [Fact]
    public void Searching_With_A_Style_Class_Should_Use_Exact_Case_Sensitive_Matching()
    {
        var root = new Grid();
        root.Children.Add(new Label { AutomationId = "first", StyleClass = ["primary", "wide"] });
        root.Children.Add(new Label { AutomationId = "second", StyleClass = ["Primary"] });
        var service = CreateService(root);

        var result = service.Search(new SearchRequest { StyleClass = "primary" });

        Assert.Equal("first", Assert.Single(result.Matches).Name);
    }

    [Fact]
    public void Searching_With_A_Missing_Style_Class_Should_Return_No_Matches()
    {
        var label = new Label { StyleClass = ["primary", "wide"] };

        var result = CreateService(label).Search(new SearchRequest { StyleClass = "missing" });

        Assert.Empty(result.Matches);
    }

    [Fact]
    public void Searching_With_A_Pseudo_Class_Should_Remain_Unsupported()
    {
        var exception = Assert.Throws<InspectorRpcException>(() =>
            CreateService(new Grid()).Search(new SearchRequest { PseudoClass = ":focus" }));

        Assert.Equal(InspectorErrorCode.UnsupportedCapability, exception.Code);
    }

    [Fact]
    public void Searching_With_Paging_Should_Report_The_Full_Match_Count()
    {
        var root = new Grid();
        root.Children.Add(new Label());
        root.Children.Add(new Label());
        root.Children.Add(new Label());
        var service = CreateService(root);

        var result = service.Search(new SearchRequest
        {
            Type = "Label",
            TypeMatch = "exact",
            Offset = 1,
            MaxResults = 1,
        });

        Assert.Equal(3, result.TotalMatches);
        Assert.Single(result.Matches);
        Assert.True(result.Truncated);
    }

    [Fact]
    public void Getting_Ancestors_Should_Return_The_Nearest_Logical_Parent_First()
    {
        var root = new Grid { AutomationId = "root" };
        var container = new ContentView { AutomationId = "container" };
        var label = new Label { AutomationId = "leaf" };
        container.Content = label;
        root.Children.Add(container);
        var service = CreateService(root);
        var search = service.Search(new SearchRequest { Name = "leaf" });

        var result = service.GetAncestors(
            new NodeRef(search.SnapshotId, Assert.Single(search.Matches).NodeId));

        Assert.Equal(["container", "root"], result.Ancestors.Select(item => item.Name));
    }

    private static MauiTreeService CreateService(IVisualTreeElement root)
        => new(new MauiNodeRegistry(), new FakeRoots(root));

    private sealed class FakeRoots(params IVisualTreeElement[] roots) : IMauiRootsProvider
    {
        public IReadOnlyList<IVisualTreeElement> GetRoots() => roots;
    }

    private sealed class CycleNode : IVisualTreeElement
    {
        public IVisualTreeElement? Child { get; set; }
        public IReadOnlyList<IVisualTreeElement> GetVisualChildren()
            => Child is null ? [] : [Child];
        public IVisualTreeElement? GetVisualParent() => null;
    }
}
