using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using XamlMcp.Avalonia.Compat;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Values;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Tests.Compat;
using Xunit;

namespace XamlMcp.Tests.Values;

public class StyleServiceTests
{
    [Fact]
    public async Task GetStyles_On_A_Themed_Shown_Button_Should_Report_A_Theme_Or_Style_Frame_With_Setters()
    {
        var compat = AvaloniaCompat.Create();
        var registry = new NodeRegistry();
        var service = new StyleService(registry, compat.GetAppliedStyleFrames);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Content = "hi" };
            var window = new Window { Content = button };
            window.Show();

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);

            var styles = service.GetStyles(new NodeRef(snapshotId, nodeId));
            window.Close();
            return styles;
        });

        Assert.False(result.Degraded);
        Assert.Null(result.DegradationReason);

        var styled = result.Frames.Where(f => f.FrameType is "Theme" or "Style").ToList();
        Assert.NotEmpty(styled);
        Assert.Contains(styled, f => f.Setters.Count > 0);
    }

    [Fact]
    public async Task GetStyles_With_The_Shim_Forced_Off_Should_Fall_Back_To_Public_Styles_And_Report_Degraded()
    {
        var registry = new NodeRegistry();
        var forcedOff = CompatMember<Func<AvaloniaObject, IReadOnlyList<StyleFrameInfo>>>.Failed(
            "appliedStyleFrames", "forced off for test");
        var service = new StyleService(registry, forcedOff);

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button { Content = "hi" };
            var window = new Window { Content = button };
            window.Styles.Add(new Style(x => x.OfType<Button>())
            {
                Setters = { new Setter(Button.BackgroundProperty, Brushes.Red) },
            });
            window.Show();

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);

            var styles = service.GetStyles(new NodeRef(snapshotId, nodeId));
            window.Close();
            return styles;
        });

        Assert.True(result.Degraded);
        Assert.Equal("forced off for test", result.DegradationReason);

        var frame = Assert.Single(result.Frames, f => f.Setters.Any(s => s.Property == "Background"));
        Assert.Equal("Style", frame.FrameType);
        Assert.False(frame.IsActive);
        Assert.NotNull(frame.Selector);
    }

    [Fact]
    public async Task GetStyles_With_A_Stale_Ref_Should_Throw_StaleSnapshot()
    {
        var registry = new NodeRegistry();
        var compat = AvaloniaCompat.Create();
        var service = new StyleService(registry, compat.GetAppliedStyleFrames);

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
            () => HeadlessFixture.Dispatch(() => service.GetStyles(staleRef)));

        Assert.Equal(InspectorErrorCode.StaleSnapshot, ex.Code);
    }
}
