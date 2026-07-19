using System.Windows;
using System.Windows.Controls;
using XamlMcp.Protocol;
using XamlMcp.Wpf.Nodes;
using XamlMcp.Wpf.Values;
using Xunit;

namespace XamlMcp.Wpf.Tests.Values;

public sealed class WpfStyleServiceTests
{
    [Fact]
    public async Task Styles_Should_Always_Be_Degraded_And_Walk_BasedOn_Setters_And_Triggers()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var basis = new Style(typeof(Button));
            basis.Setters.Add(new Setter(Control.FontSizeProperty, 14d));
            var style = new Style(typeof(Button), basis);
            style.Setters.Add(new Setter(FrameworkElement.WidthProperty, 80d));
            style.Triggers.Add(new Trigger
            {
                Property = UIElement.IsMouseOverProperty,
                Value = true,
                Setters = { new Setter(Control.FontWeightProperty, FontWeights.Bold) },
            });
            var button = new Button { Style = style };
            var nodes = new WpfNodeRegistry();
            var nodeRef = new NodeRef(nodes.BeginSnapshot(), nodes.Record(button));

            var result = new WpfStyleService(nodes).GetStyles(nodeRef);

            Assert.True(result.Degraded);
            Assert.Equal(WpfStyleService.DegradationReason, result.DegradationReason);
            Assert.Equal(2, result.Frames.Count(frame => frame.FrameType == "Style"));
            Assert.Contains(result.Frames.SelectMany(frame => frame.Setters), setter => setter.Property == "Width");
            var trigger = Assert.Single(result.Frames, frame => frame.FrameType == "Trigger");
            Assert.False(trigger.IsActive);
            Assert.Null(trigger.Selector);
            Assert.Equal("StyleTrigger", trigger.Priority);
            return 0;
        });
    }
}
