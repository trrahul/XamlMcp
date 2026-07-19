using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using XamlMcp.Protocol;
using XamlMcp.WinUI.Nodes;
using XamlMcp.WinUI.Values;
using Xunit;

namespace XamlMcp.WinUI.Tests.Values;

public sealed class WinUiStyleServiceTests
{
    [Fact]
    public async Task Styles_Should_Always_Be_Degraded_And_Walk_BasedOn_Setters()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var basis = new Style(typeof(Button));
            basis.Setters.Add(new Setter(Control.FontSizeProperty, 14d));
            var style = new Style(typeof(Button)) { BasedOn = basis };
            style.Setters.Add(new Setter(FrameworkElement.WidthProperty, 80d));
            var button = new Button { Style = style };
            root.Children.Add(button);
            try
            {
                var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
                var nodeRef = new NodeRef(nodes.BeginSnapshot(), nodes.Record(button));

                var result = new WinUiStyleService(nodes).GetStyles(nodeRef);

                Assert.True(result.Degraded);
                Assert.Equal(WinUiStyleService.DegradationReason, result.DegradationReason);
                Assert.Equal(2, result.Frames.Count);
                Assert.Contains(result.Frames.SelectMany(frame => frame.Setters), setter => setter.Property == "Width");
                Assert.All(result.Frames, frame => Assert.Equal("Style", frame.Priority));
            }
            finally { root.Children.Remove(button); }
            return true;
        });
    }
}
