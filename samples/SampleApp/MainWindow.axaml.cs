using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using System.Windows.Input;

namespace SampleApp;

/// <summary>The sample's one window: every tool in the toolkit gets a named target
/// (design §11) - a counter for input+digest, a flyout for the popup journal, a bound
/// command for the action/command path.</summary>
public partial class MainWindow : Window
{
    private int _count;

    public MainWindow()
    {
        // Assigned before InitializeComponent so the {Binding RunCommand} in the XAML has a
        // non-null value the moment DataContext is applied below; the command body itself
        // only touches commandStatus lazily, once InitializeComponent has run.
        RunCommand = new DelegateCommand(parameter => commandStatus.Text = $"ran:{parameter}");

        InitializeComponent();

        searchBox.ItemsSource = new[] { "Austria", "Australia", "Belgium", "Brazil", "Canada" };
        bigList.ItemsSource = Enumerable.Range(0, 1000).Select(i => $"Item {i}").ToList();

        DataContext = this;
    }

    public ICommand RunCommand { get; }

    private void OnIncrement(object? sender, RoutedEventArgs e) => counterText.Text = (++_count).ToString();

    private void OnFlyout(object? sender, RoutedEventArgs e) => FlyoutBase.ShowAttachedFlyout(flyoutButton);

    private void OnMenuNew(object? sender, RoutedEventArgs e) => menuStatus.Text = "menu:new";

    private void OnMenuAbout(object? sender, RoutedEventArgs e) => menuStatus.Text = "menu:about";

    private void OnContextCopy(object? sender, RoutedEventArgs e) => menuStatus.Text = "menu:copy";
}

/// <summary>Minimal ICommand for the command-slot demo; always executable (same tiny
/// inline pattern as TestHost's).</summary>
internal sealed class DelegateCommand(Action<object?> execute) : ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => execute(parameter);
}
