using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Tests.Compat;
using Xunit;

namespace XamlMcp.Tests.Nodes;

public class PopupRegistryTests
{
    [Fact]
    public async Task Opening_A_Popup_Should_Register_Its_TopLevel()
    {
        using var registry = new PopupRegistry();

        var matched = await HeadlessFixture.Dispatch(() =>
        {
            var target = new Button();
            var popup = new Popup { PlacementTarget = target, Child = new Border() };
            var window = new Window { Content = new Panel { Children = { target, popup } } };
            window.Show();

            popup.IsOpen = true;
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            var expectedTopLevel = TopLevel.GetTopLevel(popup.Child);
            var topLevels = registry.OpenPopupTopLevels();
            return topLevels.Count == 1 && ReferenceEquals(topLevels[0], expectedTopLevel);
        });

        Assert.True(matched);
    }

    [Fact]
    public async Task Closing_The_Popup_Should_Remove_It()
    {
        using var registry = new PopupRegistry();

        var emptyAfterClose = await HeadlessFixture.Dispatch(() =>
        {
            var target = new Button();
            var popup = new Popup { PlacementTarget = target, Child = new Border() };
            var window = new Window { Content = new Panel { Children = { target, popup } } };
            window.Show();

            popup.IsOpen = true;
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            popup.IsOpen = false;
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            return registry.OpenPopupTopLevels().Count == 0;
        });

        Assert.True(emptyAfterClose);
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
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            return ((Visual)window, TopLevel.GetTopLevel(popup.Child));
        });

        using var registry = new PopupRegistry();

        var matched = await HeadlessFixture.Dispatch(() =>
        {
            registry.Seed(new[] { root });
            var topLevels = registry.OpenPopupTopLevels();
            return topLevels.Count == 1 && ReferenceEquals(topLevels[0], expectedTopLevel);
        });

        Assert.True(matched);
    }

    [Fact]
    public async Task Dispose_Should_Stop_Tracking_New_Popups()
    {
        var registry = new PopupRegistry();
        registry.Dispose();

        var empty = await HeadlessFixture.Dispatch(() =>
        {
            var target = new Button();
            var popup = new Popup { PlacementTarget = target, Child = new Border() };
            var window = new Window { Content = new Panel { Children = { target, popup } } };
            window.Show();

            popup.IsOpen = true;
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            return registry.OpenPopupTopLevels().Count == 0;
        });

        Assert.True(empty);
    }
}
