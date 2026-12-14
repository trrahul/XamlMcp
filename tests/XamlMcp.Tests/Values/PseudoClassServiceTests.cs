using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Media;
using Avalonia.Styling;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Values;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Tests.Compat;
using Xunit;

namespace XamlMcp.Tests.Values;

public class PseudoClassServiceTests
{
    [Fact]
    public async Task Discovery_Should_Include_Inactive_Built_In_And_Inherited_Pseudo_Classes()
    {
        var result = await HeadlessFixture.Dispatch(() =>
        {
            var registry = new NodeRegistry();
            var checkBox = new CheckBox { IsChecked = false, IsEnabled = false };
            var snapshot = registry.BeginSnapshot();
            return new PseudoClassService(registry).GetPseudoClasses(new NodeRef(snapshot, registry.Record(checkBox)));
        });

        Assert.Contains(new PseudoClassDto(":checked", false, true), result.PseudoClasses);
        Assert.Contains(new PseudoClassDto(":unchecked", true, true), result.PseudoClasses);
        Assert.Contains(new PseudoClassDto(":pointerover", false, true), result.PseudoClasses);
        Assert.Contains(new PseudoClassDto(":disabled", true, true), result.PseudoClasses);
        Assert.False(result.Truncated);
    }

    [Fact]
    public async Task Discovery_Should_Merge_Custom_Declarations_And_Active_Names_Without_Mutation()
    {
        var result = await HeadlessFixture.Dispatch(() =>
        {
            var registry = new NodeRegistry();
            var control = new DerivedPseudoControl();
            control.Classes.Add("ordinary-style-class");
            ((IPseudoClasses)control.Classes).Add(":runtime");
            ((IPseudoClasses)control.Classes).Add(":duplicate");
            var before = control.Classes.ToArray();
            var snapshot = registry.BeginSnapshot();
            var result = new PseudoClassService(registry).GetPseudoClasses(new NodeRef(snapshot, registry.Record(control)));
            Assert.Equal(before, control.Classes);
            return result;
        });

        Assert.Contains(new PseudoClassDto(":base", false, true), result.PseudoClasses);
        Assert.Contains(new PseudoClassDto(":derived", false, true), result.PseudoClasses);
        Assert.Contains(new PseudoClassDto(":runtime", true, false), result.PseudoClasses);
        Assert.Equal(new PseudoClassDto(":duplicate", true, true),
            Assert.Single(result.PseudoClasses, item => item.Name == ":duplicate"));
        Assert.DoesNotContain(result.PseudoClasses, item => item.Name == "ordinary-style-class");
        Assert.Equal(result.PseudoClasses.OrderBy(item => item.Name, StringComparer.Ordinal), result.PseudoClasses);
        Assert.False(result.Truncated);
    }

    [Fact]
    public async Task Discovery_Should_Bound_The_Number_Of_Names_And_Report_Truncation()
    {
        var result = await HeadlessFixture.Dispatch(() =>
        {
            var registry = new NodeRegistry();
            var element = new StyledElement();
            var classes = (IPseudoClasses)element.Classes;
            for (var index = 0; index <= PseudoClassRules.MaxClasses; index++) classes.Add($":custom-{index}");
            var snapshot = registry.BeginSnapshot();
            return new PseudoClassService(registry).GetPseudoClasses(new NodeRef(snapshot, registry.Record(element)));
        });

        Assert.Equal(PseudoClassRules.MaxClasses, result.PseudoClasses.Count);
        Assert.All(result.PseudoClasses, item => Assert.True(item.IsActive));
        Assert.True(result.Truncated);
    }

    [Fact]
    public async Task Discovery_Should_Omit_An_Oversized_Name_Instead_Of_Returning_An_Altered_Identity()
    {
        var result = await HeadlessFixture.Dispatch(() =>
        {
            var registry = new NodeRegistry();
            var element = new StyledElement();
            ((IPseudoClasses)element.Classes).Add(":" + new string('x', PseudoClassRules.MaxNameLength));
            var snapshot = registry.BeginSnapshot();
            return new PseudoClassService(registry).GetPseudoClasses(new NodeRef(snapshot, registry.Record(element)));
        });

        Assert.Empty(result.PseudoClasses);
        Assert.True(result.Truncated);
    }

    [Fact]
    public async Task Discovery_Should_Reject_A_Non_StyledElement()
    {
        var exception = await HeadlessFixture.Dispatch(() =>
        {
            var registry = new NodeRegistry();
            var transform = new RotateTransform();
            var snapshot = registry.BeginSnapshot();
            var reference = new NodeRef(snapshot, registry.Record(transform));
            return Assert.Throws<InspectorRpcException>(() => new PseudoClassService(registry).GetPseudoClasses(reference));
        });

        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
    }

    [Fact]
    public async Task Discovery_Should_Reject_A_Stale_Snapshot()
    {
        var exception = await HeadlessFixture.Dispatch(() =>
        {
            var registry = new NodeRegistry();
            var button = new Button();
            var snapshot = registry.BeginSnapshot();
            var reference = new NodeRef(snapshot, registry.Record(button));
            for (var index = 0; index < 4; index++) registry.BeginSnapshot();
            return Assert.Throws<InspectorRpcException>(() => new PseudoClassService(registry).GetPseudoClasses(reference));
        });

        Assert.Equal(InspectorErrorCode.StaleSnapshot, exception.Code);
    }

    [Fact]
    public async Task Set_On_Should_Add_The_Pseudo_Class_And_Off_Should_Remove_It()
    {
        var registry = new NodeRegistry();
        var service = new PseudoClassService(registry);

        var (afterOn, afterOff) = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);
            var reference = new NodeRef(snapshotId, nodeId);

            var on = service.Set(new PseudoClassRequest { Ref = reference, Name = ":pointerover", On = true });
            var off = service.Set(new PseudoClassRequest { Ref = reference, Name = ":pointerover", On = false });
            return (on, off);
        });

        Assert.Contains(":pointerover", afterOn.Classes);
        Assert.DoesNotContain(":pointerover", afterOff.Classes);
    }

    [Fact]
    public async Task Set_With_A_Name_Missing_The_Leading_Colon_Should_Normalize_It()
    {
        var registry = new NodeRegistry();
        var service = new PseudoClassService(registry);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);

            return service.Set(
                new PseudoClassRequest { Ref = new NodeRef(snapshotId, nodeId), Name = "pointerover", On = true });
        });

        Assert.Contains(":pointerover", result.Classes);
    }

    // The roadmap M5 exit criterion: a pseudo-class toggle must be *visible in props output*, not
    // just in the Classes list - this drives the toggle through a real Style activation and reads
    // the effect back via PropertyService.GetProps, the same way a client actually observes it.
    [Fact]
    public async Task Toggling_Pointerover_On_A_Styled_Button_Should_Surface_The_Style_Background_In_Props()
    {
        var registry = new NodeRegistry();
        var pseudoClasses = new PseudoClassService(registry);
        var properties = new PropertyService(registry);

        var (before, after) = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var window = new Window
            {
                Content = button,
                Styles =
                {
                    new Style(x => x.OfType<Button>().Class(":pointerover"))
                    {
                        Setters = { new Setter(Button.BackgroundProperty, Brushes.Red) },
                    },
                },
            };
            window.Show();

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);
            var reference = new NodeRef(snapshotId, nodeId);

            var beforeProps = properties.GetProps(new PropsRequest { Ref = reference, Filter = "Background" });

            pseudoClasses.Set(new PseudoClassRequest { Ref = reference, Name = ":pointerover", On = true });

            var afterProps = properties.GetProps(new PropsRequest { Ref = reference, Filter = "Background" });

            window.Close();
            return (beforeProps, afterProps);
        });

        // Before the toggle the :pointerover selector is inactive - Background may still carry a
        // priority from the default theme, but it must not be the toggled style's red (sanity
        // check that the "after" assertion below is actually exercising the toggle).
        var beforeBackground = Assert.Single(before.Properties, p => p.Name == "Background");
        Assert.NotEqual("#ffff0000", beforeBackground.Value.Text);

        var afterBackground = Assert.Single(after.Properties, p => p.Name == "Background");
        Assert.Equal(ValueKind.Brush, afterBackground.Value.Kind);
        Assert.Equal("#ffff0000", afterBackground.Value.Text);

        // Exact tier name may be "Style" or "StyleTrigger" depending on the Avalonia line - assert
        // by exclusion (design brief) rather than pin one name.
        Assert.NotEqual("LocalValue", afterBackground.Priority);
        Assert.NotEqual("Unset", afterBackground.Priority);
    }

    [Fact]
    public async Task Set_On_A_Non_StyledElement_Ref_Should_Throw_InvalidQuery()
    {
        var registry = new NodeRegistry();
        var service = new PseudoClassService(registry);

        var ex = await HeadlessFixture.Dispatch(() =>
        {
            // RotateTransform is Animatable -> AvaloniaObject, but not a StyledElement - it has no
            // Classes collection to toggle a pseudo-class on.
            var transform = new RotateTransform();
            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(transform);

            return Assert.Throws<InspectorRpcException>(() => service.Set(
                new PseudoClassRequest { Ref = new NodeRef(snapshotId, nodeId), Name = ":pointerover", On = true }));
        });

        Assert.Equal(InspectorErrorCode.InvalidQuery, ex.Code);
    }

    [Fact]
    public async Task Set_With_An_Empty_Name_Should_Throw_InvalidQuery()
    {
        var registry = new NodeRegistry();
        var service = new PseudoClassService(registry);

        var ex = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);

            return Assert.Throws<InspectorRpcException>(() => service.Set(
                new PseudoClassRequest { Ref = new NodeRef(snapshotId, nodeId), Name = "", On = true }));
        });

        Assert.Equal(InspectorErrorCode.InvalidQuery, ex.Code);
    }

    [Fact]
    public async Task Set_With_A_Stale_Ref_Should_Throw_StaleSnapshot()
    {
        var registry = new NodeRegistry();
        var service = new PseudoClassService(registry);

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

        var ex = await Assert.ThrowsAsync<InspectorRpcException>(() => HeadlessFixture.Dispatch(
            () => service.Set(new PseudoClassRequest { Ref = staleRef, Name = ":pointerover", On = true })));

        Assert.Equal(InspectorErrorCode.StaleSnapshot, ex.Code);
    }

    [PseudoClasses(":base", ":duplicate")]
    private class BasePseudoControl : Control;

    [PseudoClasses(":derived", ":duplicate")]
    private sealed class DerivedPseudoControl : BasePseudoControl;
}
