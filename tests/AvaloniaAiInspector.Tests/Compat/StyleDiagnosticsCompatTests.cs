using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaAiInspector.Agent.Compat;
using Xunit;

namespace AvaloniaAiInspector.Tests.Compat;

public class StyleDiagnosticsCompatTests
{
    [Fact]
    public void GetAppliedStyleFrames_Should_Resolve_On_This_Avalonia_Line()
    {
        var compat = AvaloniaCompat.Create();

        Assert.True(compat.GetAppliedStyleFrames.IsResolved, compat.GetAppliedStyleFrames.FailureReason);
        Assert.True(compat.Capabilities.StyleDiagnostics);
    }

    [Fact]
    public async Task A_Themed_Button_Should_Report_A_Theme_Or_Style_Frame_With_Setters()
    {
        var compat = AvaloniaCompat.Create();

        var frames = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Content = "hi" };
            var window = new Window { Content = button };
            window.Show();
            var result = compat.GetAppliedStyleFrames.Require()(button);
            window.Close();
            return result;
        });

        Assert.NotEmpty(frames);
        var styled = frames.Where(f => f.FrameType is "Theme" or "Style").ToList();
        Assert.NotEmpty(styled);
        Assert.Contains(styled, f => f.SelectorText is not null);
        Assert.Contains(styled, f => f.Setters.Count > 0);
    }

    [Fact]
    public async Task A_Locally_Set_Property_Should_Produce_A_Local_Frame_Naming_The_Property()
    {
        var compat = AvaloniaCompat.Create();

        var frames = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Content = "hi", Background = Brushes.Red };
            var window = new Window { Content = button };
            window.Show();
            var result = compat.GetAppliedStyleFrames.Require()(button);
            window.Close();
            return result;
        });

        var local = frames.Where(f => f.FrameType == "Local").ToList();
        Assert.NotEmpty(local);
        Assert.Contains(local, f => f.IsActive && f.Setters.Any(s => s.Property == "Background"));
    }
}
