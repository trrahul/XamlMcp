using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Themes.Simple;

namespace TestHost;

/// <summary>
/// Code-only fixture app for <c>LiveAttachTests</c> (no .axaml/build-task dependency): a window
/// with a counter button/text and a flyout button, giving the live test recognizable, named
/// nodes to find via <c>getTree</c>.
/// </summary>
public sealed class TestHostApp : Application
{
    public override void Initialize()
    {
        Styles.Add(new SimpleTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = CreateMainWindow();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static Window CreateMainWindow()
    {
        var counterText = new TextBlock { Name = "counterText", Text = "0" };
        var counter = 0;

        var incrementButton = new Button { Name = "incrementButton", Content = "Increment" };
        incrementButton.Click += (_, _) =>
        {
            counter++;
            counterText.Text = counter.ToString();
        };

        var flyoutButton = new Button { Name = "flyoutButton", Content = "Show flyout" };
        FlyoutBase.SetAttachedFlyout(
            flyoutButton,
            new Flyout { Content = new TextBlock { Text = "flyout content" } });

        return new Window
        {
            Title = "TestHost",
            Width = 320,
            Height = 240,
            Content = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Children = { incrementButton, counterText, flyoutButton },
            },
        };
    }
}
