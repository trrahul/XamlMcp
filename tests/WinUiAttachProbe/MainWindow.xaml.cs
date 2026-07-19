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
}
