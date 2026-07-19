using System.Reflection;
using System.Windows.Input;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;

namespace M14.WinUI.Spikes.Cases;

internal sealed class AutomationAndCommandsCase : ISpikeCase
{
    public string Id => "automation-commands";

    public async Task RunAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        var window = (MainWindow)context.Window;
        var invoked = false;
        Microsoft.UI.Xaml.RoutedEventHandler click = (_, _) => invoked = true;
        window.InputButtonElement.Click += click;
        try
        {
            Provider<IInvokeProvider>(window.InputButtonElement, PatternInterface.Invoke).Invoke();
            await YieldToDispatcherAsync(context, cancellationToken);
            SpikeAssert.True(invoked, "Invoke provider did not raise Button.Click.");

            var toggle = Provider<IToggleProvider>(window.AutomationToggleElement, PatternInterface.Toggle);
            var initialToggle = toggle.ToggleState;
            toggle.Toggle();
            SpikeAssert.True(toggle.ToggleState != initialToggle, "Toggle provider did not change state.");

            var value = Provider<IValueProvider>(window.AutomationCalendarElement, PatternInterface.Value);
            SpikeAssert.True(!string.IsNullOrWhiteSpace(value.Value), "Value provider did not expose CalendarDatePicker text.");
            var originalDate = window.AutomationCalendarElement.Date;
            var valueSetRejected = false;
            try
            {
                value.SetValue(value.Value);
            }
            catch (NotImplementedException)
            {
                valueSetRejected = true;
            }
            SpikeAssert.True(valueSetRejected, "CalendarDatePicker Value provider unexpectedly implemented SetValue.");
            SpikeAssert.True(window.AutomationCalendarElement.Date == originalDate, "Rejected value action mutated CalendarDatePicker.");

            var range = Provider<IRangeValueProvider>(window.AutomationSliderElement, PatternInterface.RangeValue);
            range.SetValue(67);
            SpikeAssert.True(window.AutomationSliderElement.Value == 67, "RangeValue provider did not edit Slider.");

            var expand = Provider<IExpandCollapseProvider>(window.AutomationComboElement, PatternInterface.ExpandCollapse);
            expand.Expand();
            await YieldToDispatcherAsync(context, cancellationToken);
            SpikeAssert.True(window.AutomationComboElement.IsDropDownOpen, "ExpandCollapse provider did not open ComboBox.");
            expand.Collapse();
            await YieldToDispatcherAsync(context, cancellationToken);
            SpikeAssert.True(!window.AutomationComboElement.IsDropDownOpen, "ExpandCollapse provider did not close ComboBox.");

            var selection = Provider<ISelectionProvider>(window.AutomationListElement, PatternInterface.Selection);
            SpikeAssert.True(!selection.CanSelectMultiple, "Single-selection ListBox reported multiple selection.");
            var secondItem = (ListBoxItem)window.AutomationListElement.Items[1];
            var listPeer = Peer(window.AutomationListElement) as ListBoxAutomationPeer ??
                throw new InvalidOperationException("ListBox did not create ListBoxAutomationPeer.");
            var itemPeer = listPeer.CreateItemAutomationPeer(secondItem);
            var selectionItem = itemPeer.GetPattern(PatternInterface.SelectionItem) as ISelectionItemProvider ??
                itemPeer as ISelectionItemProvider ??
                throw new InvalidOperationException("ListBox item peer did not expose SelectionItem.");
            selectionItem.Select();
            SpikeAssert.True(secondItem.IsSelected, "SelectionItem provider did not select the item.");
            SpikeAssert.True(selection.GetSelection().Length == 1, "Selection provider did not report the selection.");

            var scroll = Provider<IScrollProvider>(window.AutomationScrollElement, PatternInterface.Scroll);
            SpikeAssert.True(scroll.HorizontallyScrollable, "Scroll provider did not report horizontal scrolling.");
            scroll.Scroll(ScrollAmount.SmallIncrement, ScrollAmount.NoAmount);
            await YieldToDispatcherAsync(context, cancellationToken);
            if (scroll.HorizontalScrollPercent <= 0)
            {
                scroll.SetScrollPercent(50, -1);
                await YieldToDispatcherAsync(context, cancellationToken);
            }
            SpikeAssert.True(
                window.AutomationScrollElement.HorizontalOffset == 0,
                "WinUI 2.3.1 Scroll provider unexpectedly moved the in-process viewport.");
            SpikeAssert.True(
                window.AutomationScrollElement.ChangeView(50, null, null, true),
                "ScrollViewer rejected a direct public ChangeView control action.");
            await Task.Delay(100, cancellationToken);
            SpikeAssert.True(
                window.AutomationScrollElement.HorizontalOffset > 0 && scroll.HorizontalScrollPercent > 0,
                "Direct ChangeView did not update owner or provider state.");

            ExerciseCommands(window.InputButtonElement);
        }
        finally
        {
            window.InputButtonElement.Click -= click;
            window.InputButtonElement.Command = null;
            window.InputButtonElement.CommandParameter = null;
            window.InputTextBoxElement.Text = string.Empty;
            window.AutomationToggleElement.IsChecked = false;
            window.AutomationSliderElement.Value = 25;
            window.AutomationCalendarElement.Date = new DateTimeOffset(2026, 7, 19, 0, 0, 0, TimeSpan.Zero);
            window.AutomationComboElement.IsDropDownOpen = false;
            window.AutomationListElement.SelectedIndex = -1;
            window.AutomationScrollElement.ChangeView(0, 0, null, true);
        }
    }

    private static T Provider<T>(Microsoft.UI.Xaml.FrameworkElement element, PatternInterface pattern)
        where T : class
    {
        var peer = Peer(element);
        return peer.GetPattern(pattern) as T ?? peer as T ??
            throw new InvalidOperationException($"{element.GetType().Name} did not expose {pattern}.");
    }

    private static AutomationPeer Peer(Microsoft.UI.Xaml.FrameworkElement element) =>
        FrameworkElementAutomationPeer.FromElement(element) ??
            FrameworkElementAutomationPeer.CreatePeerForElement(element) ??
            throw new InvalidOperationException($"No automation peer for {element.GetType().Name}.");

    private static void ExerciseCommands(Button button)
    {
        var enabled = new ProbeCommand(true);
        button.CommandParameter = "enabled";
        button.Command = enabled;
        SpikeAssert.True(enabled.CanExecute(button.CommandParameter), "Enabled command rejected its parameter.");
        enabled.Execute(button.CommandParameter);
        SpikeAssert.True(enabled.Executions == 1 && Equals(enabled.LastParameter, "enabled"), "Enabled command did not execute exactly once.");

        var disabled = new ProbeCommand(false);
        button.CommandParameter = "disabled";
        button.Command = disabled;
        SpikeAssert.True(!disabled.CanExecute(button.CommandParameter), "Disabled command accepted its parameter.");
        if (disabled.CanExecute(button.CommandParameter))
        {
            disabled.Execute(button.CommandParameter);
        }
        SpikeAssert.True(disabled.Executions == 0, "Disabled command executed.");

        var dialog = new ContentDialog
        {
            PrimaryButtonCommand = enabled,
            SecondaryButtonCommand = disabled,
        };
        var commandSlots = dialog.GetType()
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(property => typeof(ICommand).IsAssignableFrom(property.PropertyType))
            .Where(property => property.GetValue(dialog) is ICommand)
            .Select(property => property.Name)
            .ToArray();
        SpikeAssert.True(commandSlots.Length == 2, "Ambiguous command fixture did not expose two populated command slots.");
        SpikeAssert.True(
            commandSlots.Contains(nameof(ContentDialog.PrimaryButtonCommand)) &&
            commandSlots.Contains(nameof(ContentDialog.SecondaryButtonCommand)),
            "Command-slot discovery lost property identity.");
    }

    private static Task YieldToDispatcherAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        if (!context.Window.DispatcherQueue.TryEnqueue(() => completion.TrySetResult()))
        {
            throw new InvalidOperationException("DispatcherQueue rejected automation synchronization work.");
        }

        return completion.Task;
    }

    private sealed class ProbeCommand(bool canExecute) : ICommand
    {
        public int Executions { get; private set; }

        public object? LastParameter { get; private set; }

        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter) => canExecute;

        public void Execute(object? parameter)
        {
            Executions++;
            LastParameter = parameter;
        }

        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
