using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace M14.WinUI.Spikes;

public sealed partial class MainWindow : Window
{
    private readonly TaskCompletionSource _loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public MainWindow()
    {
        InitializeComponent();
        Root.Loaded += (_, _) => _loaded.TrySetResult();
    }

    internal FrameworkElement RootElement => Root;

    internal TextBlock StatusElement => StatusText;

    internal TextBlock ThemeElement => ThemeText;

    internal UserControl StateHostElement => StateHost;

    internal FrameworkElement StateLayoutElement => StateLayout;

    internal Task WaitForLoadedAsync() => _loaded.Task;
}
