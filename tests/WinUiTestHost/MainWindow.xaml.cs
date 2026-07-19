using System.Globalization;
using System.Windows.Input;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using WinRT.Interop;

namespace WinUiTestHost;

public sealed partial class MainWindow : Window
{
    private int _count;

    public MainWindow()
    {
        InitializeComponent();
        commandButton.Command = new FixtureCommand(
            parameter => commandStatus.Text = $"ran:{parameter}");
        commandButton.CommandParameter = 42;
        var appWindow = AppWindow.GetFromWindowId(
            Win32Interop.GetWindowIdFromWindow(WindowNative.GetWindowHandle(this)));
        appWindow.Resize(new SizeInt32(640, 720));
        if (Environment.GetCommandLineArgs().Contains("--hidden", StringComparer.Ordinal))
        {
            Root.Loaded += (_, _) => appWindow.Move(new PointInt32(-32_000, -32_000));
        }
    }

    private void Increment_Click(object sender, RoutedEventArgs args)
    {
        _ = sender;
        _ = args;
        counterText.Text = (++_count).ToString(CultureInfo.InvariantCulture);
    }

    private sealed class FixtureCommand(Action<object?> execute) : ICommand
    {
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute(parameter);
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
}
