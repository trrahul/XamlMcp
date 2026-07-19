using Microsoft.UI.Xaml;
using XamlMcp.WinUI;

namespace WinUiSampleApp;

public partial class App : Application
{
    private MainWindow? _window;
#if DEBUG
    private WinUiXamlMcpSession? _xamlMcp;
    private IDisposable? _windowRegistration;
#endif

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _ = args;
        _window = new MainWindow();
#if DEBUG
        _xamlMcp = WinUiXamlMcp.Attach();
        _windowRegistration = _xamlMcp.RegisterWindow(_window);
        _window.Closed += OnWindowClosed;
#endif
        _window.Activate();
    }

#if DEBUG
    private async void OnWindowClosed(object sender, WindowEventArgs args)
    {
        _ = sender;
        _ = args;
        _windowRegistration?.Dispose();
        _windowRegistration = null;
        if (_xamlMcp is { } session)
        {
            _xamlMcp = null;
            await session.DisposeAsync();
        }
    }
#endif
}
