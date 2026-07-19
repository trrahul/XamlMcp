using Microsoft.UI.Xaml;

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

    internal Task WaitForLoadedAsync() => _loaded.Task;
}
