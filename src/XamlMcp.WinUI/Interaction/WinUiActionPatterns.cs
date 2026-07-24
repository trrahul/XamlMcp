using System.Collections.Frozen;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace XamlMcp.WinUI.Interaction;

internal static class WinUiActionPatterns
{
    public const string Invoke = "invoke";
    public const string Toggle = "toggle";
    public const string Value = "value";
    public const string RangeValue = "rangeValue";
    public const string Expand = "expand";
    public const string Collapse = "collapse";
    public const string Select = "select";
    public const string AddToSelection = "addToSelection";
    public const string RemoveFromSelection = "removeFromSelection";
    public const string Scroll = "scroll";
    public const string Command = "command";

    /// <summary>Every verb <see cref="WinUiActionService"/> can dispatch, including Command.</summary>
    internal static readonly FrozenSet<string> DispatchableVerbs = new[]
    {
        Invoke, Toggle, Value, RangeValue, Expand, Collapse,
        Select, AddToSelection, RemoveFromSelection, Scroll, Command,
    }.ToFrozenSet(StringComparer.Ordinal);

    public static IReadOnlyList<string> Discover(FrameworkElement element, bool hasCommandSlot)
    {
        if (element is Control { IsEnabled: false }) { return []; }

        var peer = WinUiAutomation.TryGetPeer(element);
        var result = new List<string>();
        var invoke = Provider<IInvokeProvider>(peer, PatternInterface.Invoke);
        var toggle = Provider<IToggleProvider>(peer, PatternInterface.Toggle);
        var value = Provider<IValueProvider>(peer, PatternInterface.Value);
        var range = Provider<IRangeValueProvider>(peer, PatternInterface.RangeValue);
        var expand = Provider<IExpandCollapseProvider>(peer, PatternInterface.ExpandCollapse);
        var selection = Provider<ISelectionItemProvider>(peer, PatternInterface.SelectionItem);
        var scroll = Provider<IScrollProvider>(peer, PatternInterface.Scroll);

        if (invoke is not null) { result.Add(Invoke); }
        if (element is ToggleButton || toggle is not null) { result.Add(Toggle); }
        if (element is TextBox { IsReadOnly: false } || value is { IsReadOnly: false }) { result.Add(Value); }
        if (element is RangeBase || range is { IsReadOnly: false }) { result.Add(RangeValue); }
        if (element is ComboBox || expand is not null)
        {
            result.Add(Expand);
            result.Add(Collapse);
        }
        if (element is SelectorItem || selection is not null)
        {
            result.Add(Select);
            if (CanAddToSelection(element, selection)) { result.Add(AddToSelection); }
            result.Add(RemoveFromSelection);
        }
        if (element is ScrollViewer || scroll is not null) { result.Add(Scroll); }
        if (hasCommandSlot)
        {
            result.Add(Command);
        }
        return result;
    }

    public static bool CanAddToSelection(
        FrameworkElement element,
        ISelectionItemProvider? selectionProvider)
    {
        if (element is not SelectorItem item) { return selectionProvider is not null; }
        return ItemsControl.ItemsControlFromItemContainer(item) switch
        {
            ListBox { SelectionMode: not SelectionMode.Single } => true,
            ListViewBase { SelectionMode: not ListViewSelectionMode.Single } => true,
            Selector => false,
            _ => selectionProvider is not null,
        };
    }

    private static T? Provider<T>(AutomationPeer? peer, PatternInterface pattern)
        where T : class
    {
        try { return WinUiAutomation.TryGetProvider<T>(peer, pattern); }
        catch (Exception) { return null; }
    }
}
