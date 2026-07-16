using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using AvaloniaAiInspector.Agent.Nodes;
using AvaloniaAiInspector.Tests.Compat;
using Xunit;

namespace AvaloniaAiInspector.Tests.Nodes;

public class PopupRegistryTests
{
    [Fact]
    public async Task Opening_A_Popup_Should_Register_Its_TopLevel()
    {
        using var registry = new PopupRegistry();

        var (expectedTopLevel, opened) = await HeadlessFixture.Dispatch(() =>
        {
            var target = new Button();
            var popup = new Popup { PlacementTarget = target, Child = new Border() };
            var window = new Window { Content = new Panel { Children = { target, popup } } };
            window.Show();

            popup.IsOpen = true;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            var topLevel = TopLevel.GetTopLevel(popup.Child);
            var stillOpen = popup.IsOpen;
            return (topLevel, stillOpen);
        });

        Assert.True(opened);
        var topLevels = registry.OpenPopupTopLevels();
        var topLevel = Assert.Single(topLevels);
        Assert.Same(expectedTopLevel, topLevel);
    }

    [Fact]
    public async Task Closing_The_Popup_Should_Remove_It()
    {
        using var registry = new PopupRegistry();

        await HeadlessFixture.Dispatch(() =>
        {
            var target = new Button();
            var popup = new Popup { PlacementTarget = target, Child = new Border() };
            var window = new Window { Content = new Panel { Children = { target, popup } } };
            window.Show();

            popup.IsOpen = true;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            popup.IsOpen = false;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            return true;
        });

        Assert.Empty(registry.OpenPopupTopLevels());
    }

    [Fact]
    public async Task Seed_Should_Find_A_Popup_Opened_Before_The_Registry_Existed()
    {
        var (root, expectedTopLevel) = await HeadlessFixture.Dispatch(() =>
        {
            var target = new Button();
            var popup = new Popup { PlacementTarget = target, Child = new Border() };
            var window = new Window { Content = new Panel { Children = { target, popup } } };
            window.Show();

            popup.IsOpen = true;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            return ((Visual)window, TopLevel.GetTopLevel(popup.Child));
        });

        using var registry = new PopupRegistry();
        registry.Seed(new[] { root });

        var topLevels = registry.OpenPopupTopLevels();
        var topLevel = Assert.Single(topLevels);
        Assert.Same(expectedTopLevel, topLevel);
    }

    [Fact]
    public async Task Dispose_Should_Stop_Tracking_New_Popups()
    {
        var registry = new PopupRegistry();
        registry.Dispose();

        await HeadlessFixture.Dispatch(() =>
        {
            var target = new Button();
            var popup = new Popup { PlacementTarget = target, Child = new Border() };
            var window = new Window { Content = new Panel { Children = { target, popup } } };
            window.Show();

            popup.IsOpen = true;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            return true;
        });

        Assert.Empty(registry.OpenPopupTopLevels());
    }
}
