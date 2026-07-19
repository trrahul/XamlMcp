using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using WinRT.Interop;
using XamlMcp.WinUI;

namespace WinUiSampleApp;

public partial class App : Application
{
    private MainWindow? _window;
    private SecondaryWindow? _secondaryWindow;
    private bool _hidden;
#if DEBUG
    private WinUiXamlMcpSession? _xamlMcp;
    private IDisposable? _windowRegistration;
    private IDisposable? _secondaryWindowRegistration;
#endif

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _ = args;
        _hidden = Environment.GetCommandLineArgs().Contains("--hidden", StringComparer.Ordinal);
        _window = new MainWindow();
        if (_hidden && _window.Content is FrameworkElement root)
        {
            MoveOffScreenWhenLoaded(_window, root);
        }
#if DEBUG
        _xamlMcp = WinUiXamlMcp.Attach();
        _windowRegistration = _xamlMcp.RegisterWindow(_window);
        _ = EnsureSecondaryWindow();
        _window.Closed += OnWindowClosed;
#endif
        _window.Activate();
    }

    internal void OpenSecondaryWindow() => EnsureSecondaryWindow().Activate();

    private SecondaryWindow EnsureSecondaryWindow()
    {
        if (_secondaryWindow is not null)
        {
            return _secondaryWindow;
        }

        var window = new SecondaryWindow();
        _secondaryWindow = window;
        if (_hidden && window.Content is FrameworkElement root)
        {
            MoveOffScreenWhenLoaded(window, root);
        }
#if DEBUG
        _secondaryWindowRegistration = _xamlMcp?.RegisterWindow(window);
#endif
        window.Closed += OnSecondaryWindowClosed;
        return window;
    }

    private static void MoveOffScreenWhenLoaded(Window window, FrameworkElement root)
        => root.Loaded += (_, _) => AppWindow.GetFromWindowId(
                Win32Interop.GetWindowIdFromWindow(WindowNative.GetWindowHandle(window)))
            .Move(new PointInt32(-32_000, -32_000));

    private void OnSecondaryWindowClosed(object sender, WindowEventArgs args)
    {
        _ = args;
        if (sender is Window window)
        {
            window.Closed -= OnSecondaryWindowClosed;
        }
#if DEBUG
        _secondaryWindowRegistration?.Dispose();
        _secondaryWindowRegistration = null;
#endif
        _secondaryWindow = null;
    }

#if DEBUG
    private async void OnWindowClosed(object sender, WindowEventArgs args)
    {
        _ = sender;
        _ = args;
        _secondaryWindow?.Close();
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
