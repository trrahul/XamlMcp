using System.Globalization;
using Microsoft.UI.Xaml;

namespace WinUiAttachProbe;

public sealed partial class MainWindow : Window
{
    private int _count;

    public MainWindow() => InitializeComponent();

    private void Increment_Click(object sender, RoutedEventArgs args)
    {
        _ = sender;
        _ = args;
        consumerCount.Text = (++_count).ToString(CultureInfo.InvariantCulture);
    }

    private void Close_Click(object sender, RoutedEventArgs args)
    {
        _ = sender;
        _ = args;

        // Defer the shutdown so the invoking RPC completes before the agent goes away.
        DispatcherQueue.TryEnqueue(async () =>
        {
            if (Application.Current is App app) await app.ShutdownAgentAsync();
            Application.Current.Exit();
        });
    }
}
