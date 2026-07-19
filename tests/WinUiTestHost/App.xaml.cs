using Microsoft.UI.Xaml;
using XamlMcp.WinUI;

namespace WinUiTestHost;

public partial class App : Application
{
    private WinUiXamlMcpSession? _session;
    private IDisposable? _registration;
    private MainWindow? _window;

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _ = args;
        _session = WinUiXamlMcp.Attach();
        _window = new MainWindow();
        _registration = _session.RegisterWindow(_window);
        _window.Closed += OnWindowClosed;
        _window.Activate();
    }

    private async void OnWindowClosed(object sender, WindowEventArgs args)
    {
        _ = sender;
        _ = args;
        _registration?.Dispose();
        _registration = null;
        if (_session is { } session)
        {
            _session = null;
            await session.DisposeAsync();
        }
    }
}
