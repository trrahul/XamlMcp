using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace WpfSampleApp;

public partial class MainWindow : Window
{
    private int _count;
    private int _repeatCount;

    public MainWindow()
    {
        RunCommand = new SampleCommand(
            parameter => commandStatus.Text = $"command:{parameter}");
        DisabledCommand = new SampleCommand(
            _ => commandStatus.Text = "command:unexpected",
            _ => false);
        InitializeComponent();
        DataContext = this;
    }

    public ICommand RunCommand { get; }

    public ICommand DisabledCommand { get; }

    private void Increment_Click(object sender, RoutedEventArgs e)
        => counterText.Text = (++_count).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private void Repeat_Click(object sender, RoutedEventArgs e)
        => repeatStatus.Text = $"repeat:{++_repeatCount}";

    private void Hyperlink_Click(object sender, RoutedEventArgs e)
        => hyperlinkStatus.Text = "hyperlink:invoked";

    private void Password_Changed(object sender, RoutedEventArgs e)
        => passwordStatus.Text = $"password:{((System.Windows.Controls.PasswordBox)sender).Password.Length}";

    private void OpenDialog_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Title = "XamlMcp WPF sample picker", CheckFileExists = false };
        dialogStatus.Text = picker.ShowDialog(this) == true ? picker.FileName : "Cancelled";
    }

    private sealed class SampleCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
        : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object? parameter) => canExecute?.Invoke(parameter) ?? true;

        public void Execute(object? parameter) => execute(parameter);
    }
}
