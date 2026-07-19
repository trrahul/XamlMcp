using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace WpfTestHost;

public partial class MainWindow : Window
{
    private int _count;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = this;
        RunCommand = new FixtureCommand(parameter => commandStatus.Text = $"ran:{parameter}");
    }

    public ICommand RunCommand { get; }

    private void Increment_Click(object sender, RoutedEventArgs e)
        => counterText.Text = (++_count).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private void Popup_Click(object sender, RoutedEventArgs e) => fixturePopup.IsOpen = true;

    private void OpenDialog_Click(object sender, RoutedEventArgs e)
    {
        dialogStatus.Text = "dialog-opening";
        var picker = new OpenFileDialog { Title = "XamlMcp WPF fixture picker", CheckFileExists = false };
        dialogStatus.Text = picker.ShowDialog(this) == true ? picker.FileName : "dialog-cancelled";
    }

    private sealed class FixtureCommand(Action<object?> execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute(parameter);
    }
}
