using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Input;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using WinRT.Interop;

namespace WinUiSampleApp;

public sealed partial class MainWindow : Window
{
    private int _count;
    private int _observedItemCount = 1;
    private int _swapCount;
    private bool _alternateProbeColor;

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
        UpdateObservedItems();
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

    private void AddObservedItem_Click(object sender, RoutedEventArgs args)
    {
        _ = sender;
        _ = args;
        _observedItemCount++;
        UpdateObservedItems();
    }

    private void RemoveObservedItem_Click(object sender, RoutedEventArgs args)
    {
        _ = sender;
        _ = args;
        if (_observedItemCount > 1)
        {
            _observedItemCount--;
            UpdateObservedItems();
        }
    }

    private void ChangeObservedColor_Click(object sender, RoutedEventArgs args)
    {
        _ = sender;
        _ = args;
        _alternateProbeColor = !_alternateProbeColor;
        observationProbe.Background = new SolidColorBrush(
            _alternateProbeColor ? Colors.OrangeRed : Colors.BlueViolet);
    }

    private void SwapContent_Click(object sender, RoutedEventArgs args)
    {
        _ = sender;
        _ = args;
        _swapCount++;
        swappedContentHost.Content = new TextBlock
        {
            Name = $"swappedContent{_swapCount}",
            Text = $"Swapped content {_swapCount}",
        };
    }

    private void OpenFlyout_Click(object sender, RoutedEventArgs args)
    {
        _ = sender;
        _ = args;
        if (samplePopup.IsOpen)
        {
            samplePopup.IsOpen = false;
        }
        samplePopup.HorizontalOffset = openFlyoutButton.ActualOffset.X;
        samplePopup.VerticalOffset = openFlyoutButton.ActualOffset.Y + openFlyoutButton.ActualHeight;
        samplePopup.IsOpen = true;
    }

    private void OpenSecondWindow_Click(object sender, RoutedEventArgs args)
    {
        _ = sender;
        _ = args;
        ((App)Application.Current).OpenSecondaryWindow();
    }

    private void OpenDialog_Click(object sender, RoutedEventArgs args)
    {
        _ = sender;
        _ = args;
        const int capacity = 32_768;
        var fileName = Marshal.AllocHGlobal(capacity * sizeof(char));
        try
        {
            Marshal.Copy(new byte[capacity * sizeof(char)], 0, fileName, capacity * sizeof(char));
            var dialog = new OpenFileName
            {
                StructSize = (uint)Marshal.SizeOf<OpenFileName>(),
                Owner = WindowNative.GetWindowHandle(this),
                Filter = "All files\0*.*\0\0",
                File = fileName,
                MaxFile = capacity,
                Title = "XamlMcp WinUI sample picker",
                Flags = 0x0008_0000u | 0x0000_0008u,
            };
            dialogStatus.Text = "dialog-opening";
            dialogStatus.Text = GetOpenFileName(ref dialog)
                ? Marshal.PtrToStringUni(fileName) ?? "dialog-selected"
                : $"dialog-cancelled:{CommDlgExtendedError()}";
        }
        finally
        {
            Marshal.FreeHGlobal(fileName);
        }
    }

    private void UpdateObservedItems()
        => observedItems.ItemsSource = Enumerable.Range(1, _observedItemCount)
            .Select(index => $"Observed item {index}")
            .ToArray();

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

    [DllImport("comdlg32.dll", EntryPoint = "GetOpenFileNameW", CharSet = CharSet.Unicode,
        SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetOpenFileName(ref OpenFileName dialog);

    [DllImport("comdlg32.dll")]
    private static extern uint CommDlgExtendedError();

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OpenFileName
    {
        public uint StructSize;
        public IntPtr Owner;
        public IntPtr Instance;
        public string? Filter;
        public IntPtr CustomFilter;
        public uint MaxCustomFilter;
        public uint FilterIndex;
        public IntPtr File;
        public uint MaxFile;
        public IntPtr FileTitle;
        public uint MaxFileTitle;
        public string? InitialDirectory;
        public string? Title;
        public uint Flags;
        public ushort FileOffset;
        public ushort FileExtension;
        public string? DefaultExtension;
        public IntPtr CustomData;
        public IntPtr Hook;
        public string? TemplateName;
        public IntPtr Reserved;
        public uint ReservedValue;
        public uint ExtendedFlags;
    }
}
