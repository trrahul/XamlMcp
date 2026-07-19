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
        incrementButton.AddHandler(
            Mouse.MouseDownEvent,
            new MouseButtonEventHandler(Increment_MouseDown),
            handledEventsToo: true);
        incrementButton.AddHandler(
            Mouse.MouseUpEvent,
            new MouseButtonEventHandler(Increment_MouseUp),
            handledEventsToo: true);
    }

    public ICommand RunCommand { get; }

    public ICommand DisabledCommand { get; }

    private void Increment_Click(object sender, RoutedEventArgs e)
        => counterText.Text = (++_count).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private void Increment_MouseDown(object sender, MouseButtonEventArgs e)
        => matrixStatus.Text = $"input:pointer-down:{e.ChangedButton}";

    private void Increment_MouseUp(object sender, MouseButtonEventArgs e)
        => matrixStatus.Text = $"input:pointer-up:{e.ChangedButton}";

    private void Repeat_Click(object sender, RoutedEventArgs e)
        => repeatStatus.Text = $"repeat:{++_repeatCount}";

    private void Hyperlink_Click(object sender, RoutedEventArgs e)
        => hyperlinkStatus.Text = "hyperlink:invoked";

    private void Password_Changed(object sender, RoutedEventArgs e)
        => passwordStatus.Text = $"password:{((System.Windows.Controls.PasswordBox)sender).Password.Length}";

    private void MenuRun_Click(object sender, RoutedEventArgs e)
        => popupStatus.Text = "menu:run";

    private void ContextCopy_Click(object sender, RoutedEventArgs e)
        => popupStatus.Text = "context:copy";

    private void InputTarget_MouseMove(object sender, MouseEventArgs e)
        => inputStatus.Text = "input:move";

    private void InputTarget_KeyDown(object sender, KeyEventArgs e)
        => inputStatus.Text = $"input:key-down:{e.Key}";

    private void InputTarget_KeyUp(object sender, KeyEventArgs e)
        => inputStatus.Text = $"input:key-up:{e.Key}";

    private void InputTarget_TextInput(object sender, TextCompositionEventArgs e)
        => inputStatus.Text = $"input:type:{e.Text}";

    private async void TransientPopup_Click(object sender, RoutedEventArgs e)
    {
        transientPopup.IsOpen = true;
        await Task.Delay(25);
        transientPopup.IsOpen = false;
        popupStatus.Text = "popup:transient-closed";
    }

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
