using System.Windows;
using Microsoft.Win32;

namespace WpfSampleApp;

public partial class MainWindow : Window
{
    private int _count;
    public MainWindow() => InitializeComponent();

    private void Increment_Click(object sender, RoutedEventArgs e)
        => counterText.Text = (++_count).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private void OpenDialog_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Title = "XamlMcp WPF sample picker", CheckFileExists = false };
        dialogStatus.Text = picker.ShowDialog(this) == true ? picker.FileName : "Cancelled";
    }
}
