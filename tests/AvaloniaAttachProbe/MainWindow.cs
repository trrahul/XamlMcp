using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AvaloniaAttachProbe;

public sealed class MainWindow : Window
{
    public MainWindow()
    {
        Title = "Avalonia package consumer";
        Width = 360;
        Height = 180;

        var status = new TextBlock { Name = "statusLabel", Text = "ready" };
        var run = new Button { Name = "runButton", Content = "Run" };
        run.Click += (_, _) =>
        {
            if (string.Equals(status.Text, "close", StringComparison.Ordinal))
            {
                (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
                    ?.Shutdown();
            }
            else
            {
                status.Text = "ran";
            }
        };

        Content = new StackPanel
        {
            Children =
            {
                status,
                run,
            },
        };
    }
}
