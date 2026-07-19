using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Nodes;
using XamlMcp.Wpf.Values;
using Xunit;

namespace XamlMcp.Wpf.Tests.Values;

public sealed class WpfPropertyServiceTests
{
    [Fact]
    public async Task GetProps_Should_Discover_Descriptor_Local_And_Attached_Dependency_Properties()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var button = new Button { Width = 42 };
            Grid.SetRow(button, 3);
            var (service, nodeRef) = CreateService(button);

            var result = service.GetProps(new PropsRequest { Ref = nodeRef });

            Assert.Contains(result.Properties, row =>
                row.OwnerType == nameof(FrameworkElement) && row.Name == nameof(FrameworkElement.Width));
            Assert.Contains(result.Properties, row =>
                row.OwnerType == nameof(Grid) && row.Name == "Row" && row.Value.Text == "3");
            Assert.Contains("invoke", result.Patterns);
            Assert.Contains("command", result.Patterns);
            Assert.Contains(result.CommandSlots, slot =>
                slot.OwnerType == nameof(System.Windows.Controls.Primitives.ButtonBase)
                && slot.CommandProperty == nameof(System.Windows.Controls.Primitives.ButtonBase.Command));
            Assert.Equal(
                result.Properties.Count,
                result.Properties.Select(row => (row.OwnerType, row.Name)).Distinct().Count());
            return 0;
        });
    }

    [Fact]
    public async Task SetProp_Should_Set_Clear_Filter_And_Report_Value_Source_Priorities()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var parent = new Border { DataContext = "inherited" };
            var button = new Button();
            parent.Child = button;
            button.Style = new Style(typeof(Button))
            {
                Setters = { new Setter(FrameworkElement.WidthProperty, 24d) },
            };
            var (service, nodeRef) = CreateService(button);

            var initial = service.GetProps(new PropsRequest { Ref = nodeRef, Filter = "Width" });
            var width = Assert.Single(initial.Properties, row => row.Name == "Width");
            Assert.Equal("Style", width.Priority);

            var set = service.SetProp(new SetPropRequest
            {
                Ref = nodeRef,
                Name = "Width",
                Value = new ValueDto(ValueKind.Number, "48", null, null, false),
            });
            Assert.Equal("48", set.EffectiveValue.Text);
            Assert.Equal("Local", set.NewPriority);

            var clear = service.SetProp(new SetPropRequest
            {
                Ref = nodeRef,
                Name = "Width",
                Value = new ValueDto(ValueKind.Unset, null, null, null, false),
            });
            Assert.Equal("24", clear.EffectiveValue.Text);
            Assert.Equal("Style", clear.NewPriority);

            var inherited = service.GetProps(new PropsRequest { Ref = nodeRef, Filter = "DataContext" });
            Assert.Equal("Inherited", Assert.Single(inherited.Properties).Priority);
            var defaultHeight = service.GetProps(new PropsRequest { Ref = nodeRef, Filter = "Height" });
            Assert.Equal(
                "Default",
                Assert.Single(defaultHeight.Properties, row => row.Name == "Height").Priority);
            return 0;
        });
    }

    [Fact]
    public async Task GetProps_Should_Normalize_An_Active_Style_Trigger_Source()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var style = new Style(typeof(Button));
            style.Triggers.Add(new Trigger
            {
                Property = FrameworkElement.TagProperty,
                Value = "hot",
                Setters = { new Setter(FrameworkElement.WidthProperty, 36d) },
            });
            var button = new Button { Style = style, Tag = "hot" };
            var (service, nodeRef) = CreateService(button);

            var result = service.GetProps(new PropsRequest { Ref = nodeRef, Filter = "Width" });

            Assert.Equal(
                "StyleTrigger",
                Assert.Single(result.Properties, row => row.Name == "Width").Priority);
            return 0;
        });
    }

    [Fact]
    public async Task SetProp_Should_Reject_ReadOnly_Ambiguous_Unknown_And_Invalid_Writes()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var target = new CollisionTarget();
            target.SetValue(FirstOwner.SharedProperty, 1);
            target.SetValue(SecondOwner.SharedProperty, 2);
            var (service, nodeRef) = CreateService(target);

            AssertCode(InspectorErrorCode.InvalidQuery, () => service.SetProp(Request(nodeRef, null, "Shared", "3")));
            var selected = service.SetProp(Request(nodeRef, nameof(SecondOwner), "Shared", "4"));
            Assert.Equal("4", selected.EffectiveValue.Text);
            Assert.Equal(1, target.GetValue(FirstOwner.SharedProperty));

            AssertCode(InspectorErrorCode.NotSettable, () => service.SetProp(Request(
                nodeRef, nameof(CollisionTarget), "ReadOnly", "1")));
            AssertCode(InspectorErrorCode.InvalidQuery, () => service.SetProp(Request(
                nodeRef, null, "Missing", "1")));
            AssertCode(InspectorErrorCode.InvalidQuery, () => service.SetProp(Request(
                nodeRef, nameof(SecondOwner), "Shared", "bad")));
            return 0;
        });
    }

    private static SetPropRequest Request(NodeRef nodeRef, string? owner, string name, string text)
        => new()
        {
            Ref = nodeRef,
            Owner = owner,
            Name = name,
            Value = new ValueDto(ValueKind.Number, text, null, null, false),
        };

    private static void AssertCode(InspectorErrorCode code, Action action)
        => Assert.Equal(code, Assert.Throws<InspectorRpcException>(action).Code);

    private static (WpfPropertyService Service, NodeRef Ref) CreateService(DependencyObject node)
    {
        var nodes = new WpfNodeRegistry();
        var snapshot = nodes.BeginSnapshot();
        var id = nodes.Record(node);
        return (new WpfPropertyService(nodes), new NodeRef(snapshot, id));
    }

    private sealed class CollisionTarget : DependencyObject
    {
        private static readonly DependencyPropertyKey ReadOnlyPropertyKey =
            DependencyProperty.RegisterReadOnly(
                "ReadOnly", typeof(int), typeof(CollisionTarget), new PropertyMetadata(0));

        public static readonly DependencyProperty ReadOnlyProperty = ReadOnlyPropertyKey.DependencyProperty;

        public CollisionTarget() => SetValue(ReadOnlyPropertyKey, 7);
    }

    private sealed class FirstOwner : DependencyObject
    {
        public static readonly DependencyProperty SharedProperty = DependencyProperty.RegisterAttached(
            "Shared", typeof(int), typeof(FirstOwner), new PropertyMetadata(0));
    }

    private sealed class SecondOwner : DependencyObject
    {
        public static readonly DependencyProperty SharedProperty = DependencyProperty.RegisterAttached(
            "Shared", typeof(int), typeof(SecondOwner), new PropertyMetadata(0));
    }
}
