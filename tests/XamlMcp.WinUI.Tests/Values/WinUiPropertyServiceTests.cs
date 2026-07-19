using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Nodes;
using XamlMcp.WinUI.Values;
using Xunit;

namespace XamlMcp.WinUI.Tests.Values;

public sealed class WinUiPropertyServiceTests
{
    [Fact]
    public async Task Props_Should_Expose_Known_ReadOnly_And_Attached_Properties_With_Honest_Sources()
    {
        await WithButtonAsync(button =>
        {
            var style = new Style(typeof(Button));
            style.Setters.Add(new Setter(FrameworkElement.WidthProperty, 24d));
            button.Style = style;
            Grid.SetRow(button, 3);
            var (service, nodeRef) = CreateService(button);

            var result = service.GetProps(new PropsRequest { Ref = nodeRef });

            var width = Assert.Single(result.Properties,
                row => row.OwnerType == nameof(FrameworkElement) && row.Name == "Width");
            Assert.Equal("non-local", width.Priority);
            Assert.Equal("24", width.Value.Text);
            Assert.Contains(result.Properties, row =>
                row.OwnerType == nameof(Grid) && row.Name == "Row" && row.Value.Text == "3"
                && row.Priority == "local");
            Assert.Contains(result.Properties, row => row.Name == "ActualWidth" && row.IsReadOnly);
            Assert.Contains("invoke", result.Patterns);
            Assert.Contains("command", result.Patterns);
            Assert.Contains(result.CommandSlots, slot =>
                slot.OwnerType == nameof(Microsoft.UI.Xaml.Controls.Primitives.ButtonBase)
                && slot.CommandProperty == nameof(Button.Command));
            Assert.Equal(result.Properties.Count,
                result.Properties.Select(row => (row.OwnerType, row.Name)).Distinct().Count());
        });
    }

    [Fact]
    public async Task SetProp_Should_Set_Clear_Filter_And_Reject_Invalid_Or_ReadOnly_Writes()
    {
        await WithButtonAsync(button =>
        {
            var style = new Style(typeof(Button));
            style.Setters.Add(new Setter(FrameworkElement.WidthProperty, 24d));
            button.Style = style;
            var (service, nodeRef) = CreateService(button);

            var set = service.SetProp(new SetPropRequest
            {
                Ref = nodeRef,
                Name = "Width",
                Value = new ValueDto(ValueKind.Number, "48", null, null, false),
            });
            Assert.Equal("48", set.EffectiveValue.Text);
            Assert.Equal("local", set.NewPriority);

            var clear = service.SetProp(new SetPropRequest
            {
                Ref = nodeRef,
                Owner = nameof(FrameworkElement),
                Name = "Width",
                Value = new ValueDto(ValueKind.Unset, null, null, null, false),
            });
            Assert.Equal("24", clear.EffectiveValue.Text);
            Assert.Equal("non-local", clear.NewPriority);
            Assert.Single(service.GetProps(new PropsRequest { Ref = nodeRef, Filter = "ActualWidth" }).Properties);

            AssertCode(InspectorErrorCode.NotSettable, () => service.SetProp(Request(nodeRef, "ActualWidth", "1")));
            AssertCode(InspectorErrorCode.InvalidQuery, () => service.SetProp(Request(nodeRef, "Missing", "1")));
            AssertCode(InspectorErrorCode.InvalidQuery, () => service.SetProp(Request(nodeRef, "Width", "bad")));
        });
    }

    [Fact]
    public async Task Property_Catalog_Should_Ignore_A_Custom_Clr_Property_That_Shadows_A_Base_Wrapper()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(_ =>
        {
            var entries = WinUiPropertyCatalog.Collect(new ShadowWidthControl());

            var width = Assert.Single(entries, entry =>
                entry.OwnerType == typeof(FrameworkElement) && entry.Name == nameof(FrameworkElement.Width));
            Assert.Equal(typeof(double), width.PropertyType);
            return true;
        });
    }

    private static SetPropRequest Request(NodeRef nodeRef, string name, string text) => new()
    {
        Ref = nodeRef,
        Name = name,
        Value = new ValueDto(ValueKind.Number, text, null, null, false),
    };

    private static void AssertCode(InspectorErrorCode code, Action action)
        => Assert.Equal(code, Assert.Throws<InspectorRpcException>(action).Code);

    private static (WinUiPropertyService Service, NodeRef Ref) CreateService(DependencyObject node)
    {
        var nodes = new WinUiNodeRegistry(node.DispatcherQueue);
        var snapshot = nodes.BeginSnapshot();
        var id = nodes.Record(node);
        return (new WinUiPropertyService(nodes), new NodeRef(snapshot, id));
    }

    private static async Task WithButtonAsync(Action<Button> assertion)
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var button = new Button { Content = "value probe" };
            root.Children.Add(button);
            try { assertion(button); }
            finally { root.Children.Remove(button); }
            return true;
        });
    }

    private sealed class ShadowWidthControl : Control
    {
        public new string Width => "shadow";
    }
}
