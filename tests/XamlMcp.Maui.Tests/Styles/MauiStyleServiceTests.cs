using Microsoft.Maui.Controls;
using XamlMcp.Maui.Nodes;
using XamlMcp.Maui.Styles;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Maui.Tests.Styles;

public sealed class MauiStyleServiceTests
{
    [Fact]
    public void Styles_Should_Reconstruct_BasedOn_Setters_And_Style_Classes_As_Degraded_Frames()
    {
        var basis = new Style(typeof(Button));
        basis.Setters.Add(new Setter { Property = VisualElement.OpacityProperty, Value = 0.75d });
        var style = new Style(typeof(Button)) { BasedOn = basis };
        style.Setters.Add(new Setter { Property = Button.TextProperty, Value = "Run" });
        var button = new Button { Style = style, StyleClass = ["primary", "wide"] };
        var nodes = new MauiNodeRegistry();
        var reference = new NodeRef(nodes.BeginSnapshot(), nodes.Record(button));

        var result = new MauiStyleService(nodes).GetStyles(reference);

        Assert.True(result.Degraded);
        Assert.Equal(MauiStyleService.DegradationReason, result.DegradationReason);
        Assert.Equal(2, result.Frames.Count(frame => frame.FrameType == "Style"));
        Assert.Contains(result.Frames.SelectMany(frame => frame.Setters), setter =>
            setter.Property == nameof(Button.Text) && setter.ValueText == "Run");
        Assert.Contains(result.Frames.SelectMany(frame => frame.Setters), setter =>
            setter.Property == nameof(VisualElement.Opacity) && setter.ValueText == "0.75");
        Assert.Equal(
            [".primary", ".wide"],
            result.Frames.Where(frame => frame.FrameType == "StyleClass")
                .Select(frame => frame.Selector));
    }

    [Fact]
    public void Style_Walk_Should_Stop_On_A_BasedOn_Cycle()
    {
        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter { Property = Button.TextProperty, Value = "one" });
        style.BasedOn = style;

        var frames = MauiStyleService.ReadStyleFrames(style, []);

        Assert.Single(frames, frame => frame.FrameType == "Style");
    }

    [Fact]
    public void Style_Walk_Should_Bound_Frames_And_Setters()
    {
        var style = new Style(typeof(Button));
        for (var index = 0; index < 400; index++)
        {
            style.Setters.Add(new Setter { Property = Button.TextProperty, Value = new string('x', 200) });
        }
        var classes = Enumerable.Range(0, 400).Select(index => $"class-{index}").ToArray();

        var frames = MauiStyleService.ReadStyleFrames(style, classes);

        Assert.InRange(frames.Count, 1, MauiStyleService.MaximumFrames);
        Assert.All(frames, frame => Assert.InRange(frame.Setters.Count, 0, MauiStyleService.MaximumSettersPerFrame));
        Assert.All(
            frames.SelectMany(frame => frame.Setters).Where(setter => setter.ValueText is not null),
            setter => Assert.InRange(setter.ValueText!.Length, 0, MauiStyleService.MaximumSetterTextLength));
    }
}
