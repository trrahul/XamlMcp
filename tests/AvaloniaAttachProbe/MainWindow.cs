using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;

namespace AvaloniaAttachProbe;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void OnRunClick(object? sender, RoutedEventArgs args)
    {
        var status = this.FindControl<TextBlock>("statusLabel")!;
        if (string.Equals(status.Text, "close", StringComparison.Ordinal))
        {
            (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
                ?.Shutdown();
        }
        else
        {
            status.Text = "ran";
        }
    }
}
