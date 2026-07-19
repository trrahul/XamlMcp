using System.Globalization;
using System.Windows.Input;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;
using WinRT.Interop;

namespace WinUiSampleApp;

public sealed partial class MainWindow : Window
{
    private int _count;

    public MainWindow()
    {
        InitializeComponent();
        commandButton.Command = new SampleCommand(
            parameter => commandStatus.Text = $"ran:{parameter}");
        commandButton.CommandParameter = "sample-42";
        AppWindow.GetFromWindowId(
            Win32Interop.GetWindowIdFromWindow(WindowNative.GetWindowHandle(this)))
            .Resize(new SizeInt32(1100, 800));
        folderTree.Loaded += PopulateFolderTree;
        suggestText.ItemsSource = new[] { "Austria", "Australia", "Belgium", "Brazil", "Canada" };
        editableCombo.ItemsSource = new[] { "Alpha", "Beta", "Gamma" };
    }

    private void PopulateFolderTree(object sender, RoutedEventArgs args)
    {
        folderTree.Loaded -= PopulateFolderTree;
        var reports = new TreeViewNode
        {
            Content = "Reports",
        };
        var documents = new TreeViewNode
        {
            Content = "Documents",
            IsExpanded = true,
        };
        documents.Children.Add(reports);
        folderTree.RootNodes.Add(documents);
        folderTree.UpdateLayout();
    }

    private void Increment_Click(object sender, RoutedEventArgs args)
    {
        _ = sender;
        _ = args;
        counterText.Text = (++_count).ToString(CultureInfo.InvariantCulture);
    }

    private sealed class SampleCommand(Action<object?> execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => execute(parameter);
    }
}
