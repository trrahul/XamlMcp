using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Input;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Graphics;
using WinRT.Interop;

namespace WinUiTestHost;

public sealed partial class MainWindow : Window
{
    private int _count;
    private readonly DispatcherQueueTimer? _dialogSignalTimer;

    public MainWindow()
    {
        InitializeComponent();
        commandButton.Command = new FixtureCommand(
            parameter => commandStatus.Text = $"ran:{parameter}");
        commandButton.CommandParameter = 42;
        Root.PointerMoved += (_, _) => pointerStatus.Text = "pointer-moved";
        rootScroll.AddHandler(
            UIElement.PointerWheelChangedEvent,
            new PointerEventHandler((_, args) =>
                wheelStatus.Text = $"wheel:{args.GetCurrentPoint(rootScroll).Properties.MouseWheelDelta}"),
            handledEventsToo: true);
        Root.KeyDown += (_, args) => keyStatus.Text = $"key:{args.Key}";
        var appWindow = AppWindow.GetFromWindowId(
            Win32Interop.GetWindowIdFromWindow(WindowNative.GetWindowHandle(this)));
        appWindow.Resize(new SizeInt32(640, 720));
        if (Environment.GetCommandLineArgs().Contains("--hidden", StringComparer.Ordinal))
        {
            Root.Loaded += (_, _) => appWindow.Move(new PointInt32(-32_000, -32_000));
        }
        else
        {
            appWindow.Move(new PointInt32(80, 80));
        }
        if (Environment.GetEnvironmentVariable("XAMLMCP_WINUI_DIALOG_SIGNAL") is { Length: > 0 } signal)
        {
            _dialogSignalTimer = DispatcherQueue.CreateTimer();
            _dialogSignalTimer.Interval = TimeSpan.FromMilliseconds(50);
            _dialogSignalTimer.Tick += (_, _) =>
            {
                if (!File.Exists(signal)) return;
                _dialogSignalTimer.Stop();
                File.Delete(signal);
                OpenNativeDialog();
            };
            _dialogSignalTimer.Start();
        }
    }

    private void Increment_Click(object sender, RoutedEventArgs args)
    {
        _ = sender;
        _ = args;
        counterText.Text = (++_count).ToString(CultureInfo.InvariantCulture);
    }

    private void WindowedPopupCombo_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        _ = sender;
        _ = args;
        popupStatus.Text = windowedPopupCombo.SelectedItem is ComboBoxItem item
            ? $"selected:{item.Content}"
            : "popup-idle";
    }

    private void WindowedPopupItem_PointerEntered(object sender, PointerRoutedEventArgs args)
    {
        _ = sender;
        _ = args;
        popupStatus.Text = "popup-ready";
    }

    private void OpenDialog_Click(object sender, RoutedEventArgs args)
    {
        _ = sender;
        _ = args;
        OpenNativeDialog();
    }

    private void OpenNativeDialog()
    {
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
                Title = "XamlMcp WinUI fixture picker",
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

    private sealed class FixtureCommand(Action<object?> execute) : ICommand
    {
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute(parameter);
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
}
