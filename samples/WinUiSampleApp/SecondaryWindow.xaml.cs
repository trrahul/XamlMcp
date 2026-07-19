using Microsoft.UI.Xaml;

namespace WinUiSampleApp;

public sealed partial class SecondaryWindow : Window
{
    public SecondaryWindow() => InitializeComponent();

    private void CloseSecondary_Click(object sender, RoutedEventArgs args)
    {
        _ = sender;
        _ = args;
        Close();
    }
}
