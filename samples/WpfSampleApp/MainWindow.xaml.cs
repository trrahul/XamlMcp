using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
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

        virtualList.ItemsSource = Enumerable.Range(0, 1000)
            .Select(index => $"List item {index:0000}")
            .ToArray();

        var root = new TreeViewItem { Name = "virtualRoot", Header = "Virtual root" };
        for (var index = 0; index < 200; index++)
        {
            root.Items.Add(new TreeViewItem
            {
                Name = $"virtualTreeItem{index:000}",
                Header = $"Tree item {index:000}",
            });
        }
        virtualTree.Items.Add(root);

        matrixGrid.ItemsSource = Enumerable.Range(0, 500)
            .Select(index => new GridRow(index, $"Grid item {index:000}"))
            .ToArray();

        for (var index = 1; index <= 40; index++)
        {
            richDocument.Blocks.Add(new Paragraph(
                new Run($"Rich paragraph {index:00} keeps the document visibly scrollable.")));
        }
        documentViewer.Document = CreateFixedDocument();
        richTextBox.AddHandler(
            ScrollViewer.ScrollChangedEvent,
            new ScrollChangedEventHandler(RichTextBox_ScrollChanged));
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

    private void MatrixGrid_LoadingRow(object sender, DataGridRowEventArgs e)
    {
        if (e.Row.Item is GridRow row)
        {
            e.Row.Name = $"gridRow{row.Id}";
        }
    }

    private void MatrixGridCell_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is DataGridCell cell)
        {
            cell.DataContextChanged -= MatrixGridCell_DataContextChanged;
            cell.DataContextChanged += MatrixGridCell_DataContextChanged;
            NameGridCell(cell);
        }
    }

    private void MatrixGridCell_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        => NameGridCell((DataGridCell)sender);

    private void RichTextBox_ScrollChanged(object sender, ScrollChangedEventArgs e)
        => richTextStatus.Text = $"richtext:scroll:{e.VerticalOffset.ToString(
            System.Globalization.CultureInfo.InvariantCulture)}";

    private static void NameGridCell(DataGridCell cell)
    {
        if (cell.DataContext is GridRow row)
        {
            var column = cell.Column.Header?.ToString() ?? "Cell";
            cell.Name = $"gridCell{row.Id}{column}";
        }
    }

    private static FixedDocument CreateFixedDocument()
    {
        var document = new FixedDocument();
        for (var index = 1; index <= 2; index++)
        {
            var page = new FixedPage { Width = 600, Height = 800 };
            var label = new TextBlock
            {
                FontSize = 36,
                Text = $"Document page {index}",
            };
            FixedPage.SetLeft(label, 60);
            FixedPage.SetTop(label, 60);
            page.Children.Add(label);
            document.Pages.Add(new PageContent { Child = page });
        }
        return document;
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

    private sealed record GridRow(int Id, string Name);
}
