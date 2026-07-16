using Avalonia;
using Avalonia.Controls;
using AvaloniaAiInspector.Agent.Nodes;
using AvaloniaAiInspector.Agent.Values;
using AvaloniaAiInspector.Protocol;
using AvaloniaAiInspector.Protocol.JsonRpc;
using AvaloniaAiInspector.Tests.Compat;
using Xunit;

namespace AvaloniaAiInspector.Tests.Values;

public class PropertyServiceTests
{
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

        // A second BeginSnapshot (as a fresh getTree call would trigger) invalidates staleRef.
        await HeadlessFixture.Dispatch(() => registry.BeginSnapshot());

        var ex = await Assert.ThrowsAsync<InspectorRpcException>(
            () => HeadlessFixture.Dispatch(() => service.GetProps(new PropsRequest { Ref = staleRef })));

        Assert.Equal(InspectorErrorCode.StaleSnapshot, ex.Code);
    }
}
