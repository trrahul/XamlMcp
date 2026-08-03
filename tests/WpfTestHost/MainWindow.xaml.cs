using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Data;
using System.Globalization;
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
        bindingHealthy.SetBinding(TextBlock.TextProperty, new Binding(nameof(BindingName)));
        bindingMissingSource.SetBinding(TextBlock.TextProperty, new Binding(nameof(BindingName)));
        bindingWrongPath.SetBinding(TextBlock.TextProperty, new Binding("Missing"));
        bindingConverterFailure.SetBinding(TextBlock.TextProperty, new Binding(nameof(BindingName))
        {
            Converter = FailingConverter.Instance,
        });
    }

    public ICommand RunCommand { get; }

    public string BindingName => "Ada";

    private void Increment_Click(object sender, RoutedEventArgs e)
        => counterText.Text = (++_count).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private void FailureTrigger_Click(object sender, RoutedEventArgs e)
    {
        BindingOperations.ClearBinding(bindingWrongPath, TextBlock.TextProperty);
        PresentationTraceSources.SetTraceLevel(bindingWrongPath, PresentationTraceLevel.High);
        bindingWrongPath.SetBinding(TextBlock.TextProperty, new Binding("MissingAfterAction"));
    }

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

    private sealed class FailingConverter : IValueConverter
    {
        public static FailingConverter Instance { get; } = new();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => DependencyProperty.UnsetValue;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
