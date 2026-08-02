using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Tests.Compat;
using Xunit;

namespace XamlMcp.Tests.Nodes;

public class SearchTests
{
    [Fact]
    public async Task Search_Should_Stop_After_Ten_Thousand_Visited_Nodes()
    {
        var service = await HeadlessFixture.Dispatch(() =>
        {
            var panel = new StackPanel();
            for (var index = 0; index < 10_001; index++)
            {
                panel.Children.Add(new Border());
            }
            var window = new Window { Content = panel };
            window.Show();
            return new TreeService(new NodeRegistry(), new ListRootsProvider(window));
        });

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() =>
            HeadlessFixture.Dispatch(() => service.Search(new SearchRequest { Name = "missing" })));

        Assert.Equal(InspectorErrorCode.TooLarge, exception.Code);
    }

    [Fact]
    public async Task Search_By_Exact_Type_Should_Match_Only_That_Type()
    {
        var service = await BuildService();

        var result = await HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { Type = "Button", TypeMatch = "exact" }));

        Assert.Equal(2, result.TotalMatches);
        Assert.All(result.Matches, m => Assert.Equal(nameof(Button), m.Type));
    }

    [Fact]
    public async Task Search_By_Substring_Type_Should_Match_Case_Insensitively()
    {
        var service = await BuildService();

        var result = await HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { Type = "Butt" }));

        Assert.Equal(2, result.TotalMatches);
        Assert.All(result.Matches, m => Assert.Equal(nameof(Button), m.Type));
    }

    [Fact]
    public async Task Search_By_Name_Should_Match_Exact()
    {
        var service = await BuildService();

        var result = await HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { Name = "ok" }));

        Assert.Equal(1, result.TotalMatches);
        Assert.Equal("ok", result.Matches[0].Name);
    }

    [Fact]
    public async Task Search_By_AutomationId_Should_Expose_It_In_KeyProps()
    {
        var service = await BuildService();
        var result = await HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { AutomationId = "save-button" }));

        var match = Assert.Single(result.Matches);
        Assert.Equal("save-button", match.KeyProps!["automationId"]);
    }

    [Fact]
    public async Task Search_By_StyleClass_Should_Match_Non_Pseudo_Classes()
    {
        var service = await BuildService();

        var result = await HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { StyleClass = "primary" }));

        Assert.Equal(1, result.TotalMatches);
        Assert.Equal("ok", result.Matches[0].Name);
    }

    [Fact]
    public async Task Search_By_PseudoClass_Should_Match_Checked_CheckBox()
    {
        var service = await BuildService();

        var withoutColon = await HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { PseudoClass = "checked" }));
        var withColon = await HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { PseudoClass = ":checked" }));

        Assert.Equal(1, withoutColon.TotalMatches);
        Assert.Equal(nameof(CheckBox), withoutColon.Matches[0].Type);
        Assert.Equal(1, withColon.TotalMatches);
    }

    [Fact]
    public async Task Search_By_Text_Should_Match_Case_Insensitive_Substring()
    {
        var service = await BuildService();

        var result = await HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { Text = "HELLO" }));

        Assert.Equal(1, result.TotalMatches);
        Assert.Equal(nameof(TextBlock), result.Matches[0].Type);
    }

    [Fact]
    public async Task Search_With_Combined_Criteria_Should_Narrow_Results()
    {
        var service = await BuildService();

        var result = await HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { Type = "Button", Name = "cancel" }));

        Assert.Equal(1, result.TotalMatches);
        Assert.Equal("cancel", result.Matches[0].Name);

        var noMatch = await HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { Type = "Button", Name = "does-not-exist" }));

        Assert.Equal(0, noMatch.TotalMatches);
        Assert.Empty(noMatch.Matches);
    }

    [Fact]
    public async Task Search_Should_Return_Flat_Nodes_With_ChildCount_But_No_Children()
    {
        var service = await BuildService();

        var result = await HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { Name = "panel" }));

        Assert.Equal(1, result.TotalMatches);
        var panel = result.Matches[0];
        Assert.Null(panel.Children);
        Assert.True(panel.ChildCount > 0);
    }

    [Fact]
    public async Task Search_Should_Use_A_New_Snapshot()
    {
        var service = await BuildService();

        var first = await HeadlessFixture.Dispatch(() => service.Search(new SearchRequest { Type = "Border" }));
        var second = await HeadlessFixture.Dispatch(() => service.Search(new SearchRequest { Type = "Border" }));

        Assert.True(second.SnapshotId > first.SnapshotId);
    }

    [Fact]
    public async Task Search_With_Paging_Should_Respect_MaxResults_And_Report_Truncated()
    {
        var registry = new NodeRegistry();

        var service = await HeadlessFixture.Dispatch(() =>
        {
            var panel = new StackPanel();
            for (var i = 0; i < 5; i++)
            {
                panel.Children.Add(new Border { Classes = { "target" } });
            }

            var window = new Window { Content = panel };
            window.Show();

            return new TreeService(registry, new ListRootsProvider(window));
        });

        // Filtered by style class, not bare Type: the default Window template contributes its
        // own chrome Border elements, which a plain Type == "Border" search would also match.
        var page1 = await HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { StyleClass = "target", MaxResults = 2, Offset = 0 }));
        var page2 = await HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { StyleClass = "target", MaxResults = 2, Offset = 2 }));
        var page3 = await HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { StyleClass = "target", MaxResults = 2, Offset = 4 }));

        Assert.Equal(5, page1.TotalMatches);
        Assert.Equal(2, page1.Matches.Count);
        Assert.True(page1.Truncated);

        Assert.Equal(5, page2.TotalMatches);
        Assert.Equal(2, page2.Matches.Count);
        Assert.True(page2.Truncated);

        Assert.Equal(5, page3.TotalMatches);
        Assert.Single(page3.Matches);
        Assert.False(page3.Truncated);
    }

    [Fact]
    public async Task Search_With_Offset_Beyond_Total_Should_Return_Empty_Page_Not_Truncated()
    {
        var registry = new NodeRegistry();

        var service = await HeadlessFixture.Dispatch(() =>
        {
            var panel = new StackPanel();
            for (var i = 0; i < 5; i++)
            {
                panel.Children.Add(new Border { Classes = { "target" } });
            }

            var window = new Window { Content = panel };
            window.Show();

            return new TreeService(registry, new ListRootsProvider(window));
        });

        var result = await HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { StyleClass = "target", Offset = 50 }));

        Assert.Equal(5, result.TotalMatches);
        Assert.Empty(result.Matches);
        Assert.False(result.Truncated);
    }

    [Fact]
    public async Task Search_With_No_Criteria_Should_Throw_InvalidQuery()
    {
        var service = await BuildService();

        var ex = await Assert.ThrowsAsync<InspectorRpcException>(
            () => HeadlessFixture.Dispatch(() => service.Search(new SearchRequest())));

        Assert.Equal(InspectorErrorCode.InvalidQuery, ex.Code);
    }

    [Fact]
    public async Task Search_With_Bad_TypeMatch_Should_Throw_InvalidQuery()
    {
        var service = await BuildService();

        var ex = await Assert.ThrowsAsync<InspectorRpcException>(() => HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { Type = "Button", TypeMatch = "fuzzy" })));

        Assert.Equal(InspectorErrorCode.InvalidQuery, ex.Code);
    }

    [Fact]
    public async Task Search_With_Negative_MaxResults_Should_Throw_InvalidQuery()
    {
        var service = await BuildService();

        var ex = await Assert.ThrowsAsync<InspectorRpcException>(() => HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { Type = "Button", MaxResults = -1 })));

        Assert.Equal(InspectorErrorCode.InvalidQuery, ex.Code);
    }

    [Fact]
    public async Task Search_With_Negative_Offset_Should_Throw_InvalidQuery()
    {
        var service = await BuildService();

        var ex = await Assert.ThrowsAsync<InspectorRpcException>(() => HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { Type = "Button", Offset = -1 })));

        Assert.Equal(InspectorErrorCode.InvalidQuery, ex.Code);
    }

    [Fact]
    public async Task Search_By_StyleClass_With_Capability_Off_Should_Fail_Unsupported_Capability()
    {
        var service = await BuildService(new SearchCapabilities(StyleClass: false));

        var ex = await Assert.ThrowsAsync<InspectorRpcException>(() => HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { StyleClass = "primary" })));

        Assert.Equal(InspectorErrorCode.UnsupportedCapability, ex.Code);
    }

    [Fact]
    public async Task Search_By_PseudoClass_With_Capability_Off_Should_Fail_Unsupported_Capability()
    {
        var service = await BuildService(new SearchCapabilities(PseudoClass: false));

        var ex = await Assert.ThrowsAsync<InspectorRpcException>(() => HeadlessFixture.Dispatch(
            () => service.Search(new SearchRequest { PseudoClass = "pointerover" })));

        Assert.Equal(InspectorErrorCode.UnsupportedCapability, ex.Code);
    }

    private static async Task<TreeService> BuildService(SearchCapabilities? searchCapabilities = null)
    {
        var registry = new NodeRegistry();

        return await HeadlessFixture.Dispatch(() =>
        {
            var okButton = new Button { Name = "ok", Content = "Click" };
            AutomationProperties.SetAutomationId(okButton, "save-button");
            okButton.Classes.Add("primary");
            var cancelButton = new Button { Name = "cancel", Content = "Cancel" };
            var textBlock = new TextBlock { Text = "hello world" };
            var checkBox = new CheckBox { IsChecked = true };

            var panel = new StackPanel
            {
                Name = "panel",
                Children = { okButton, cancelButton, textBlock, checkBox },
            };
            var window = new Window { Content = panel };
            window.Show();

            return new TreeService(registry, new ListRootsProvider(window), searchCapabilities);
        });
    }

}
