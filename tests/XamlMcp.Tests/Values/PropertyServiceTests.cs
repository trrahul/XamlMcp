using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Diagnostics;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Values;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Tests.Compat;
using Xunit;

namespace XamlMcp.Tests.Values;

public class PropertyServiceTests
{
    [Fact]
    public async Task GetProps_Should_Expose_A_Redacted_Xaml_Source_Location()
    {
        var registry = new NodeRegistry();
        var service = new PropertyService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            XamlSourceInfo.SetXamlSourceInfo(
                button,
                new XamlSourceInfo(12, 9, Path.Combine(Path.GetTempPath(), "private", "MainView.axaml")));
            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);
            return service.GetProps(new PropsRequest { Ref = new NodeRef(snapshotId, nodeId) });
        });

        Assert.Equal("MainView.axaml", result.SourceLocation?.Source);
        Assert.Equal(12, result.SourceLocation?.Line);
        Assert.Equal(9, result.SourceLocation?.Column);
        Assert.True(result.SourceLocation?.PathRedacted);
    }

    // A direct AvaloniaProperty whose getter throws - regression coverage for BuildRow's
    // node.GetValue(property) call, which (unlike GetPriority's GetDiagnostic call two lines
    // below it) used to be unguarded.
    private sealed class ThrowingGetterControl : Button
    {
        public static readonly DirectProperty<ThrowingGetterControl, string> BoomProperty =
            AvaloniaProperty.RegisterDirect<ThrowingGetterControl, string>(
                "Boom", static _ => throw new InvalidOperationException("boom"));
    }

    [Fact]
    public async Task GetProps_When_A_Property_Getter_Throws_Should_Degrade_That_Row_Not_Abort_The_Read()
    {
        var registry = new NodeRegistry();
        var service = new PropertyService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var control = new ThrowingGetterControl { Content = "Click" };
            var window = new Window { Content = control };
            window.Show();

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(control);

            var props = service.GetProps(new PropsRequest { Ref = new NodeRef(snapshotId, nodeId) });
            window.Close();
            return props;
        });

        var boom = Assert.Single(result.Properties, p => p.Name == "Boom");
        Assert.Contains(nameof(InvalidOperationException), boom.Value.Summary);

        var content = Assert.Single(
            result.Properties, p => p.OwnerType == nameof(ContentControl) && p.Name == "Content");
        Assert.Equal("Click", content.Value.Text);
    }

    [Fact]
    public async Task GetProps_Should_Advertise_Patterns_As_The_Verbs_InvokeAction_Accepts()
    {
        var registry = new NodeRegistry();
        var service = new PropertyService(registry);

        var (expanderPatterns, itemPatterns) = await HeadlessFixture.Dispatch(() =>
        {
            var expander = new Expander { Header = "h", Content = "c" };
            var item = new ListBoxItem { Content = "a" };
            var window = new Window { Content = new StackPanel { Children = { expander, item } } };
            window.Show();

            var snapshotId = registry.BeginSnapshot();
            var forExpander = service.GetProps(
                new PropsRequest { Ref = new NodeRef(snapshotId, registry.Record(expander)) }).Patterns;
            var forItem = service.GetProps(
                new PropsRequest { Ref = new NodeRef(snapshotId, registry.Record(item)) }).Patterns;

            window.Close();
            return (forExpander, forItem);
        });

        // Amendment A2: discovery must round-trip into invokeAction - verbs, not UIA family names.
        Assert.Contains("expand", expanderPatterns);
        Assert.Contains("collapse", expanderPatterns);
        Assert.DoesNotContain("expandCollapse", expanderPatterns);

        Assert.Contains("select", itemPatterns);
        Assert.Contains("addToSelection", itemPatterns);
        Assert.Contains("removeFromSelection", itemPatterns);
        Assert.DoesNotContain("selectionItem", itemPatterns);
    }

    [Fact]
    public async Task GetProps_On_A_Button_Should_Report_Content_And_The_Attached_Grid_Row()
    {
        var registry = new NodeRegistry();
        var service = new PropertyService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Content = "Click" };
            Grid.SetRow(button, 2);

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);

            return service.GetProps(new PropsRequest { Ref = new NodeRef(snapshotId, nodeId) });
        });

        var content = Assert.Single(
            result.Properties, p => p.OwnerType == nameof(ContentControl) && p.Name == "Content");
        Assert.Equal("Click", content.Value.Text);

        var row = Assert.Single(result.Properties, p => p.OwnerType == nameof(Grid) && p.Name == "Row");
        Assert.Equal("2", row.Value.Text);
    }

    [Fact]
    public async Task GetProps_Should_Report_LocalValue_For_A_Set_Property_And_Unset_For_An_Untouched_One()
    {
        var registry = new NodeRegistry();
        var service = new PropertyService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Tag = "tagged" };

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);

            return service.GetProps(new PropsRequest { Ref = new NodeRef(snapshotId, nodeId) });
        });

        var tag = Assert.Single(result.Properties, p => p.Name == "Tag");
        Assert.Equal("LocalValue", tag.Priority);

        // Command is a plain styled property nothing in this test sets or styles - it must stay
        // at its default, reported as Unset priority.
        var command = Assert.Single(result.Properties, p => p.Name == "Command");
        Assert.Equal("Unset", command.Priority);
    }

    [Fact]
    public async Task Filter_Should_Narrow_Rows_To_Matching_Property_Names()
    {
        var registry = new NodeRegistry();
        var service = new PropertyService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);

            return service.GetProps(new PropsRequest
            {
                Ref = new NodeRef(snapshotId, nodeId),
                Filter = "conten",
            });
        });

        Assert.NotEmpty(result.Properties);
        Assert.All(
            result.Properties,
            p => Assert.Contains("conten", p.Name, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task GetProps_With_A_Stale_Ref_Should_Throw_StaleSnapshot()
    {
        var registry = new NodeRegistry();
        var service = new PropertyService(registry);

        var staleRef = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);
            return new NodeRef(snapshotId, nodeId);
        });

        // The current plus previous three snapshots are retained; four fresh snapshots evict staleRef.
        await HeadlessFixture.Dispatch(() =>
        {
            for (var index = 0; index < 4; index++) registry.BeginSnapshot();
            return 0;
        });

        var ex = await Assert.ThrowsAsync<InspectorRpcException>(
            () => HeadlessFixture.Dispatch(() => service.GetProps(new PropsRequest { Ref = staleRef })));

        Assert.Equal(InspectorErrorCode.StaleSnapshot, ex.Code);
    }
}
