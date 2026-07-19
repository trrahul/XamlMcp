using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using XamlMcp.Maui.Platform;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using IValueProvider = Microsoft.UI.Xaml.Automation.Provider.IValueProvider;
using ListViewSelectionMode = Microsoft.UI.Xaml.Controls.ListViewSelectionMode;
using SelectionMode = Microsoft.UI.Xaml.Controls.SelectionMode;

namespace XamlMcp.Maui.Platforms.Windows;

/// <summary>Executes WinUI control and automation-provider actions for current MAUI handler views.</summary>
internal sealed class WindowsMauiActionBackend : IMauiActionBackend
{
    private static readonly HashSet<string> s_patterns =
    [
        "invoke", "toggle", "value", "rangeValue", "expand", "collapse",
        "select", "addToSelection", "removeFromSelection", "scroll",
    ];

    public IReadOnlyList<string> GetPatterns(MauiPlatformViewLease target)
    {
        var element = Resolve(target);
        if (element is Control { IsEnabled: false }) { return []; }
        var peer = Peer(element);
        var result = new List<string>();
        if (Provider<IInvokeProvider>(peer, PatternInterface.Invoke) is not null) { result.Add("invoke"); }
        if (element is ToggleButton || Provider<IToggleProvider>(peer, PatternInterface.Toggle) is not null)
        { result.Add("toggle"); }
        if (element is TextBox { IsReadOnly: false }
            || Provider<IValueProvider>(peer, PatternInterface.Value) is { IsReadOnly: false })
        { result.Add("value"); }
        if (element is RangeBase
            || Provider<IRangeValueProvider>(peer, PatternInterface.RangeValue) is { IsReadOnly: false })
        { result.Add("rangeValue"); }
        if (element is ComboBox || Provider<IExpandCollapseProvider>(peer, PatternInterface.ExpandCollapse) is not null)
        { result.Add("expand"); result.Add("collapse"); }
        if (element is SelectorItem || Provider<ISelectionItemProvider>(peer, PatternInterface.SelectionItem) is not null)
        { result.Add("select"); result.Add("removeFromSelection"); if (CanAdd(element)) { result.Add("addToSelection"); } }
        if (element is ScrollViewer || Provider<IScrollProvider>(peer, PatternInterface.Scroll) is not null)
        { result.Add("scroll"); }
        return result;
    }

    public async Task<ActionResult> InvokeAsync(
        MauiPlatformViewLease target,
        ActionRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (!s_patterns.Contains(request.Pattern))
        {
            throw Invalid($"Unknown Windows MAUI action pattern '{request.Pattern}'.");
        }
        var element = Resolve(target);
        if (element is Control { IsEnabled: false })
        {
            throw Cannot(request.Pattern, element, "the control is disabled");
        }
        if (!GetPatterns(target).Contains(request.Pattern, StringComparer.Ordinal))
        {
            throw Cannot(request.Pattern, element, "the action provider is unavailable");
        }
        ActionResult result;
        try
        {
            result = request.Pattern switch
            {
                "invoke" => Invoke(element),
                "toggle" => Toggle(element),
                "value" => Value(element, request.Args?.Text ?? string.Empty),
                "rangeValue" => Range(element, request.Args?.Text),
                "expand" => Expand(element, true),
                "collapse" => Expand(element, false),
                "select" or "addToSelection" or "removeFromSelection"
                    => Select(element, request.Pattern),
                "scroll" => await ScrollAsync(element, request, cancellationToken),
                _ => throw Invalid($"Unknown Windows MAUI action pattern '{request.Pattern}'."),
            };
        }
        catch (InspectorRpcException) { throw; }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception) when (exception is InvalidOperationException
            or ElementNotEnabledException or ArgumentException or NotImplementedException)
        {
            throw Cannot(request.Pattern, element, exception.GetType().Name);
        }
        target.EnsureCurrent();
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    private static ActionResult Invoke(FrameworkElement element)
    {
        Required<IInvokeProvider>(element, PatternInterface.Invoke, "invoke").Invoke();
        return new ActionResult("invoke", null);
    }

    private static ActionResult Toggle(FrameworkElement element)
    {
        if (element is ToggleButton button)
        {
            var before = button.IsChecked;
            button.IsChecked = button.IsThreeState
                ? before switch { false => true, true => null, null => false }
                : before != true;
            Ensure(button.IsChecked != before, "toggle", element, "the toggle state did not change");
            return new ActionResult("toggle", Encode(button.IsChecked));
        }
        var provider = Required<IToggleProvider>(element, PatternInterface.Toggle, "toggle");
        var beforeProvider = provider.ToggleState;
        provider.Toggle();
        Ensure(provider.ToggleState != beforeProvider, "toggle", element, "the provider state did not change");
        return new ActionResult("toggle", Encode(provider.ToggleState));
    }

    private static ActionResult Value(FrameworkElement element, string text)
    {
        if (element is TextBox box)
        {
            if (box.IsReadOnly) { throw Cannot("value", element, "the control is read-only"); }
            box.Text = text;
            Ensure(string.Equals(box.Text, text, StringComparison.Ordinal), "value", element,
                "the control did not retain the requested value");
            return new ActionResult("value", Encode(box.Text));
        }
        var provider = Required<IValueProvider>(element, PatternInterface.Value, "value");
        if (provider.IsReadOnly) { throw Cannot("value", element, "the provider is read-only"); }
        provider.SetValue(text);
        Ensure(string.Equals(provider.Value, text, StringComparison.Ordinal), "value", element,
            "the provider did not retain the requested value");
        return new ActionResult("value", Encode(provider.Value));
    }

    private static ActionResult Range(FrameworkElement element, string? text)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            || !double.IsFinite(value))
        {
            throw Invalid("rangeValue requires finite numeric Args.Text");
        }
        if (element is RangeBase range)
        {
            if (value < range.Minimum || value > range.Maximum)
            { throw Invalid($"rangeValue is outside [{range.Minimum}, {range.Maximum}]"); }
            range.Value = value;
            Ensure(Equal(range.Value, value), "rangeValue", element, "the range value did not change");
            return new ActionResult("rangeValue", Encode(range.Value));
        }
        var provider = Required<IRangeValueProvider>(element, PatternInterface.RangeValue, "rangeValue");
        if (provider.IsReadOnly) { throw Cannot("rangeValue", element, "the provider is read-only"); }
        if (value < provider.Minimum || value > provider.Maximum)
        { throw Invalid($"rangeValue is outside [{provider.Minimum}, {provider.Maximum}]"); }
        provider.SetValue(value);
        Ensure(Equal(provider.Value, value), "rangeValue", element, "the provider value did not change");
        return new ActionResult("rangeValue", Encode(provider.Value));
    }

    private static ActionResult Expand(FrameworkElement element, bool expand)
    {
        var pattern = expand ? "expand" : "collapse";
        if (element is ComboBox combo)
        {
            combo.IsDropDownOpen = expand;
            Ensure(combo.IsDropDownOpen == expand, pattern, element, "the control did not reach the requested state");
            return new ActionResult(pattern, Encode(combo.IsDropDownOpen ? "Expanded" : "Collapsed"));
        }
        var provider = Required<IExpandCollapseProvider>(element, PatternInterface.ExpandCollapse, pattern);
        if (expand) { provider.Expand(); } else { provider.Collapse(); }
        var expected = expand ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
        Ensure(provider.ExpandCollapseState == expected, pattern, element, "the provider did not reach the requested state");
        return new ActionResult(pattern, Encode(provider.ExpandCollapseState));
    }

    private static ActionResult Select(FrameworkElement element, string pattern)
    {
        var selected = pattern != "removeFromSelection";
        if (Provider<ISelectionItemProvider>(Peer(element), PatternInterface.SelectionItem) is { } provider)
        {
            if (pattern == "addToSelection" && !CanAdd(element))
            { throw Cannot(pattern, element, "the owner permits only one selected item"); }
            if (pattern == "select") { provider.Select(); }
            else if (pattern == "addToSelection") { provider.AddToSelection(); }
            else { provider.RemoveFromSelection(); }
            Ensure(provider.IsSelected == selected, pattern, element, "the provider did not reach the requested state");
            return new ActionResult(pattern, Encode(provider.IsSelected));
        }
        if (element is not SelectorItem item)
        { throw Cannot(pattern, element, "the selection provider is unavailable"); }
        if (pattern == "addToSelection" && !CanAdd(element))
        { throw Cannot(pattern, element, "the owner permits only one selected item"); }
        item.IsSelected = selected;
        Ensure(item.IsSelected == selected, pattern, element, "the control did not reach the requested state");
        return new ActionResult(pattern, Encode(item.IsSelected));
    }

    private static async Task<ActionResult> ScrollAsync(
        FrameworkElement element,
        ActionRequest request,
        CancellationToken cancellationToken)
    {
        ValidatePercent(request.ScrollHorizontal, "scrollHorizontal");
        ValidatePercent(request.ScrollVertical, "scrollVertical");
        if (request.ScrollHorizontal is null && request.ScrollVertical is null)
        { throw Invalid("scroll requires at least one percentage"); }
        if (element is ScrollViewer viewer)
        {
            var horizontal = request.ScrollHorizontal is { } h ? viewer.ScrollableWidth * h / 100d : (double?)null;
            var vertical = request.ScrollVertical is { } v ? viewer.ScrollableHeight * v / 100d : (double?)null;
            var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            viewer.ViewChanged += OnViewChanged;
            try
            {
                if (!viewer.ChangeView(horizontal, vertical, null, disableAnimation: true))
                { throw Cannot("scroll", element, "ChangeView rejected the requested offset"); }
                if ((horizontal is not null && !Equal(viewer.HorizontalOffset, horizontal.Value))
                    || (vertical is not null && !Equal(viewer.VerticalOffset, vertical.Value)))
                {
                    using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    wait.CancelAfter(TimeSpan.FromSeconds(1));
                    try { await changed.Task.WaitAsync(wait.Token); }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { }
                }
            }
            finally { viewer.ViewChanged -= OnViewChanged; }
            cancellationToken.ThrowIfCancellationRequested();
            Ensure((horizontal is null || Equal(viewer.HorizontalOffset, horizontal.Value))
                && (vertical is null || Equal(viewer.VerticalOffset, vertical.Value)),
                "scroll", element, "the control did not reach the requested offset");
            return new ActionResult("scroll", null);

            void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs args)
                => changed.TrySetResult();
        }
        var provider = Required<IScrollProvider>(element, PatternInterface.Scroll, "scroll");
        provider.SetScrollPercent(request.ScrollHorizontal ?? -1, request.ScrollVertical ?? -1);
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        Ensure((request.ScrollHorizontal is not { } h2 || Equal(provider.HorizontalScrollPercent, h2))
            && (request.ScrollVertical is not { } v2 || Equal(provider.VerticalScrollPercent, v2)),
            "scroll", element, "the provider did not reach the requested percentage");
        return new ActionResult("scroll", null);
    }

    private static FrameworkElement Resolve(MauiPlatformViewLease target)
    {
        ArgumentNullException.ThrowIfNull(target);
        target.EnsureCurrent();
        var element = target.PlatformView as FrameworkElement
            ?? throw new InspectorRpcException(InspectorErrorCode.UnsupportedCapability,
                "the MAUI target is not a WinUI FrameworkElement");
        if (!element.DispatcherQueue.HasThreadAccess)
        {
            throw new InspectorRpcException(InspectorErrorCode.UnsupportedCapability,
                "the action is not running on the platform view's owning dispatcher");
        }
        return element;
    }

    private static AutomationPeer? Peer(FrameworkElement element)
    {
        try
        {
            return FrameworkElementAutomationPeer.FromElement(element)
                ?? FrameworkElementAutomationPeer.CreatePeerForElement(element);
        }
        catch (Exception) { return null; }
    }

    private static T? Provider<T>(AutomationPeer? peer, PatternInterface pattern) where T : class
    {
        try { return peer?.GetPattern(pattern) as T ?? peer as T; }
        catch (Exception) { return null; }
    }

    private static T Required<T>(FrameworkElement element, PatternInterface pattern, string name)
        where T : class
        => Provider<T>(Peer(element), pattern)
            ?? throw Cannot(name, element, "the automation provider is unavailable");

    private static bool CanAdd(FrameworkElement element)
        => element is not SelectorItem item
            || ItemsControl.ItemsControlFromItemContainer(item) switch
            {
                ListBox { SelectionMode: not SelectionMode.Single } => true,
                ListViewBase { SelectionMode: not ListViewSelectionMode.Single } => true,
                Selector => false,
                _ => true,
            };

    private static ValueDto Encode(object? value)
        => value switch
        {
            null => new ValueDto(ValueKind.Null, null, null, null, false),
            bool boolean => new ValueDto(ValueKind.Boolean, boolean ? "true" : "false", null, null, false),
            double number => new ValueDto(ValueKind.Number,
                number.ToString("R", CultureInfo.InvariantCulture), null, null, false),
            Enum enumeration => new ValueDto(ValueKind.Enum, enumeration.ToString(),
                enumeration.GetType().FullName, null, false),
            _ => new ValueDto(ValueKind.String, Convert.ToString(value, CultureInfo.InvariantCulture), null, null, false),
        };

    private static void ValidatePercent(double? value, string name)
    {
        if (value is { } percent && (!double.IsFinite(percent) || percent is < 0 or > 100))
        { throw Invalid($"{name} must be between 0 and 100"); }
    }

    private static bool Equal(double left, double right) => Math.Abs(left - right) <= 0.001;
    private static void Ensure(bool condition, string pattern, FrameworkElement element, string reason)
    { if (!condition) { throw Cannot(pattern, element, reason); } }
    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);
    private static InspectorRpcException Cannot(string pattern, FrameworkElement element, string reason)
        => new(InspectorErrorCode.CannotExecute,
            $"Pattern '{pattern}' cannot execute on {element.GetType().Name}: {reason}.");
}
