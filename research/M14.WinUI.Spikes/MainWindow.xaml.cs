using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.Graphics;
using WinRT.Interop;

namespace M14.WinUI.Spikes;

public sealed partial class MainWindow : Window
{
    private readonly TaskCompletionSource _loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public MainWindow()
    {
        InitializeComponent();
        var windowId = Win32Interop.GetWindowIdFromWindow(WindowNative.GetWindowHandle(this));
        AppWindow.GetFromWindowId(windowId).Resize(new SizeInt32(800, 800));
        AutomationCalendar.Date = new DateTimeOffset(2026, 7, 19, 0, 0, 0, TimeSpan.Zero);
        Root.Loaded += (_, _) => _loaded.TrySetResult();
    }

    internal FrameworkElement RootElement => Root;

    internal TextBlock StatusElement => StatusText;

    internal TextBlock ThemeElement => ThemeText;

    internal UserControl StateHostElement => StateHost;

    internal FrameworkElement StateLayoutElement => StateLayout;

    internal Border RenderProbeElement => RenderProbe;

    internal Button InputButtonElement => InputButton;

    internal TextBox InputTextBoxElement => InputTextBox;

    internal ToggleButton AutomationToggleElement => AutomationToggle;

    internal Slider AutomationSliderElement => AutomationSlider;

    internal CalendarDatePicker AutomationCalendarElement => AutomationCalendar;

    internal ComboBox AutomationComboElement => AutomationCombo;

    internal ListBox AutomationListElement => AutomationList;

    internal ScrollViewer AutomationScrollElement => AutomationScroll;

    internal Task WaitForLoadedAsync() => _loaded.Task;
}
