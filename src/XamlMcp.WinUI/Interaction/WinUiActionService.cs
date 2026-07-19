using System.Globalization;
using System.Windows.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Nodes;
using XamlMcp.WinUI.Values;

namespace XamlMcp.WinUI.Interaction;

/// <summary>WinUI semantic actions through per-verb public control APIs and automation providers.</summary>
public sealed class WinUiActionService(WinUiNodeRegistry nodes)
{
    /// <summary>Executes one semantic action on the owning UI thread.</summary>
    public ActionResult InvokeAction(ActionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var element = nodes.Resolve(request.Ref) as FrameworkElement
            ?? throw Invalid("The action target is not a FrameworkElement.");
        if (request.Pattern is not (
            WinUiActionPatterns.Invoke or WinUiActionPatterns.Toggle or WinUiActionPatterns.Value
            or WinUiActionPatterns.RangeValue or WinUiActionPatterns.Expand or WinUiActionPatterns.Collapse
            or WinUiActionPatterns.Select or WinUiActionPatterns.AddToSelection
            or WinUiActionPatterns.RemoveFromSelection or WinUiActionPatterns.Scroll
            or WinUiActionPatterns.Command))
        {
            throw Invalid($"Unknown action pattern '{request.Pattern}'.");
        }
        if (element is Control { IsEnabled: false })
        {
            throw Cannot(request.Pattern, element, "element is disabled");
        }
        if (request.Pattern == WinUiActionPatterns.Command)
        {
            return ExecuteCommand(element, request);
        }
        if (!WinUiActionPatterns.Discover(element, hasCommandSlot: false).Contains(request.Pattern))
        {
            throw Cannot(request.Pattern, element, "the verb is unavailable for this target");
        }
        if (request.Pattern == WinUiActionPatterns.Scroll)
        {
            ValidateScrollPercent(request.ScrollHorizontal, "scrollHorizontal");
            ValidateScrollPercent(request.ScrollVertical, "scrollVertical");
        }

        try
        {
            return request.Pattern switch
            {
                WinUiActionPatterns.Invoke => Invoke(element),
                WinUiActionPatterns.Toggle => Toggle(element),
                WinUiActionPatterns.Value => SetTextValue(element, request),
                WinUiActionPatterns.RangeValue => SetRangeValue(element, request),
                WinUiActionPatterns.Expand => ExpandCollapse(element, expand: true),
                WinUiActionPatterns.Collapse => ExpandCollapse(element, expand: false),
                WinUiActionPatterns.Select or WinUiActionPatterns.AddToSelection
                    or WinUiActionPatterns.RemoveFromSelection => SelectionItem(element, request.Pattern),
                WinUiActionPatterns.Scroll => Scroll(element, request),
                _ => throw Invalid($"Unknown action pattern '{request.Pattern}'."),
            };
        }
        catch (InspectorRpcException) { throw; }
        catch (Exception exception) when (exception is InvalidOperationException
            or ElementNotEnabledException or ArgumentException or NotImplementedException)
        {
            throw Cannot(request.Pattern, element, exception.GetType().Name);
        }
    }

    /// <summary>Executes one action and allows queue-turn postcondition checks where required.</summary>
    public async Task<ActionResult> InvokeActionAsync(
        ActionRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Pattern != WinUiActionPatterns.Scroll)
        {
            return InvokeAction(request);
        }

        ArgumentNullException.ThrowIfNull(request);
        var element = nodes.Resolve(request.Ref) as FrameworkElement
            ?? throw Invalid("The action target is not a FrameworkElement.");
        if (element is Control { IsEnabled: false })
        {
            throw Cannot(request.Pattern, element, "element is disabled");
        }
        ValidateScrollPercent(request.ScrollHorizontal, "scrollHorizontal");
        ValidateScrollPercent(request.ScrollVertical, "scrollVertical");
        if (!WinUiActionPatterns.Discover(element, hasCommandSlot: false).Contains(request.Pattern))
        {
            throw Cannot(request.Pattern, element, "the verb is unavailable for this target");
        }

        try
        {
            return await ScrollAsync(element, request, cancellationToken);
        }
        catch (InspectorRpcException) { throw; }
        catch (Exception exception) when (exception is InvalidOperationException
            or ElementNotEnabledException or ArgumentException or NotImplementedException)
        {
            throw Cannot(request.Pattern, element, exception.GetType().Name);
        }
    }

    private static ActionResult Invoke(FrameworkElement element)
    {
        Provider<IInvokeProvider>(element, PatternInterface.Invoke, WinUiActionPatterns.Invoke).Invoke();
        return new ActionResult(WinUiActionPatterns.Invoke, null);
    }

    private static ActionResult Toggle(FrameworkElement element)
    {
        if (element is ToggleButton toggleButton)
        {
            var before = toggleButton.IsChecked;
            toggleButton.IsChecked = toggleButton.IsThreeState
                ? toggleButton.IsChecked switch
                {
                    false => true,
                    true => null,
                    null => false,
                }
                : toggleButton.IsChecked != true;
            if (toggleButton.IsChecked == before)
            {
                throw Cannot(WinUiActionPatterns.Toggle, element, "state did not change");
            }
            return new ActionResult(WinUiActionPatterns.Toggle, WinUiValueCodec.Encode(toggleButton.IsChecked));
        }
        var provider = Provider<IToggleProvider>(element, PatternInterface.Toggle, WinUiActionPatterns.Toggle);
        var providerBefore = provider.ToggleState;
        provider.Toggle();
        if (provider.ToggleState == providerBefore)
        {
            throw Cannot(WinUiActionPatterns.Toggle, element, "provider state did not change");
        }
        return new ActionResult(WinUiActionPatterns.Toggle, WinUiValueCodec.Encode(provider.ToggleState));
    }

    private static ActionResult SetTextValue(FrameworkElement element, ActionRequest request)
    {
        var text = request.Args?.Text ?? string.Empty;
        if (element is TextBox textBox)
        {
            if (textBox.IsReadOnly) { throw Cannot(WinUiActionPatterns.Value, element, "control is read-only"); }
            textBox.Text = text;
            Ensure(
                string.Equals(textBox.Text, text, StringComparison.Ordinal),
                WinUiActionPatterns.Value,
                element,
                "control did not retain the requested value");
            return new ActionResult(WinUiActionPatterns.Value, WinUiValueCodec.Encode(textBox.Text));
        }
        var provider = Provider<IValueProvider>(element, PatternInterface.Value, WinUiActionPatterns.Value);
        if (provider.IsReadOnly) { throw Cannot(WinUiActionPatterns.Value, element, "provider is read-only"); }
        provider.SetValue(text);
        Ensure(
            string.Equals(provider.Value, text, StringComparison.Ordinal),
            WinUiActionPatterns.Value,
            element,
            "provider did not retain the requested value");
        return new ActionResult(WinUiActionPatterns.Value, WinUiValueCodec.Encode(provider.Value));
    }

    private static ActionResult SetRangeValue(FrameworkElement element, ActionRequest request)
    {
        if (!double.TryParse(request.Args?.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            || !double.IsFinite(value))
        {
            throw Invalid($"rangeValue requires finite numeric Args.Text; got '{request.Args?.Text}'.");
        }
        if (element is RangeBase range)
        {
            if (value < range.Minimum || value > range.Maximum)
            {
                throw Invalid($"rangeValue {value} is outside [{range.Minimum}, {range.Maximum}].");
            }
            range.Value = value;
            Ensure(Equal(range.Value, value), WinUiActionPatterns.RangeValue, element,
                "control did not retain the requested value");
            return new ActionResult(WinUiActionPatterns.RangeValue, WinUiValueCodec.Encode(range.Value));
        }
        var provider = Provider<IRangeValueProvider>(element, PatternInterface.RangeValue, WinUiActionPatterns.RangeValue);
        if (provider.IsReadOnly) { throw Cannot(WinUiActionPatterns.RangeValue, element, "provider is read-only"); }
        if (value < provider.Minimum || value > provider.Maximum)
        {
            throw Invalid($"rangeValue {value} is outside [{provider.Minimum}, {provider.Maximum}].");
        }
        provider.SetValue(value);
        Ensure(Equal(provider.Value, value), WinUiActionPatterns.RangeValue, element,
            "provider did not retain the requested value");
        return new ActionResult(WinUiActionPatterns.RangeValue, WinUiValueCodec.Encode(provider.Value));
    }

    private static ActionResult ExpandCollapse(FrameworkElement element, bool expand)
    {
        var pattern = expand ? WinUiActionPatterns.Expand : WinUiActionPatterns.Collapse;
        if (element is ComboBox comboBox)
        {
            comboBox.IsDropDownOpen = expand;
            Ensure(comboBox.IsDropDownOpen == expand, pattern, element,
                "control did not reach the requested expand state");
            return new ActionResult(
                pattern,
                WinUiValueCodec.Encode(
                    comboBox.IsDropDownOpen ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed));
        }
        var provider = Provider<IExpandCollapseProvider>(element, PatternInterface.ExpandCollapse, pattern);
        if (expand) { provider.Expand(); } else { provider.Collapse(); }
        var expected = expand ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;
        Ensure(provider.ExpandCollapseState == expected, pattern, element,
            "provider did not reach the requested expand state");
        return new ActionResult(pattern, WinUiValueCodec.Encode(provider.ExpandCollapseState));
    }

    private static ActionResult SelectionItem(FrameworkElement element, string pattern)
    {
        if (TryProvider<ISelectionItemProvider>(element, PatternInterface.SelectionItem) is { } provider)
        {
            if (pattern == WinUiActionPatterns.AddToSelection
                && !WinUiActionPatterns.CanAddToSelection(element, provider))
            {
                throw Cannot(pattern, element, "the owning selector allows only one selected item");
            }
            if (pattern == WinUiActionPatterns.Select) { provider.Select(); }
            else if (pattern == WinUiActionPatterns.AddToSelection) { provider.AddToSelection(); }
            else { provider.RemoveFromSelection(); }
            var expected = pattern != WinUiActionPatterns.RemoveFromSelection;
            Ensure(provider.IsSelected == expected, pattern, element,
                "provider did not reach the requested selection state");
            return new ActionResult(pattern, WinUiValueCodec.Encode(provider.IsSelected));
        }
        if (element is not SelectorItem item)
        {
            throw Cannot(pattern, element, "provider is unavailable");
        }
        if (pattern == WinUiActionPatterns.AddToSelection
            && !WinUiActionPatterns.CanAddToSelection(item, selectionProvider: null))
        {
            throw Cannot(pattern, element, "the owning selector allows only one selected item");
        }

        item.IsSelected = pattern != WinUiActionPatterns.RemoveFromSelection;
        var fallbackExpected = pattern != WinUiActionPatterns.RemoveFromSelection;
        Ensure(item.IsSelected == fallbackExpected, pattern, element,
            "control did not reach the requested selection state");
        return new ActionResult(pattern, WinUiValueCodec.Encode(item.IsSelected));
    }

    private static ActionResult Scroll(FrameworkElement element, ActionRequest request)
    {
        if (element is ScrollViewer viewer)
        {
            var horizontal = request.ScrollHorizontal is { } h ? viewer.ScrollableWidth * h / 100d : (double?)null;
            var vertical = request.ScrollVertical is { } v ? viewer.ScrollableHeight * v / 100d : (double?)null;
            if (!viewer.ChangeView(horizontal, vertical, null, disableAnimation: true))
            {
                throw Cannot(WinUiActionPatterns.Scroll, element, "ChangeView rejected the requested offset");
            }
            return new ActionResult(WinUiActionPatterns.Scroll, null);
        }
        var provider = Provider<IScrollProvider>(element, PatternInterface.Scroll, WinUiActionPatterns.Scroll);
        provider.SetScrollPercent(request.ScrollHorizontal ?? -1, request.ScrollVertical ?? -1);
        EnsureScrollPostcondition(provider, request, element);
        return new ActionResult(WinUiActionPatterns.Scroll, null);
    }

    private static async Task<ActionResult> ScrollAsync(
        FrameworkElement element,
        ActionRequest request,
        CancellationToken cancellationToken)
    {
        if (element is ScrollViewer viewer)
        {
            var horizontal = request.ScrollHorizontal is { } h ? viewer.ScrollableWidth * h / 100d : (double?)null;
            var vertical = request.ScrollVertical is { } v ? viewer.ScrollableHeight * v / 100d : (double?)null;
            var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            viewer.ViewChanged += OnViewChanged;
            try
            {
                if (!viewer.ChangeView(horizontal, vertical, null, disableAnimation: true))
                {
                    throw Cannot(WinUiActionPatterns.Scroll, element, "ChangeView rejected the requested offset");
                }
                if ((horizontal is not null && !Equal(viewer.HorizontalOffset, horizontal.Value))
                    || (vertical is not null && !Equal(viewer.VerticalOffset, vertical.Value)))
                {
                    using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    wait.CancelAfter(TimeSpan.FromSeconds(1));
                    try { await changed.Task.WaitAsync(wait.Token); }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { }
                }
            }
            finally
            {
                viewer.ViewChanged -= OnViewChanged;
            }
            Ensure(
                (horizontal is null || Equal(viewer.HorizontalOffset, horizontal.Value))
                && (vertical is null || Equal(viewer.VerticalOffset, vertical.Value)),
                WinUiActionPatterns.Scroll,
                element,
                "control did not reach the requested offset");
            return new ActionResult(WinUiActionPatterns.Scroll, null);

            void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs args)
                => changed.TrySetResult();
        }

        var provider = Provider<IScrollProvider>(element, PatternInterface.Scroll, WinUiActionPatterns.Scroll);
        provider.SetScrollPercent(request.ScrollHorizontal ?? -1, request.ScrollVertical ?? -1);
        await Task.Yield();
        EnsureScrollPostcondition(provider, request, element);
        return new ActionResult(WinUiActionPatterns.Scroll, null);
    }

    private static void EnsureScrollPostcondition(
        IScrollProvider provider,
        ActionRequest request,
        FrameworkElement element)
        => Ensure(
            (request.ScrollHorizontal is not { } horizontal
                || Equal(provider.HorizontalScrollPercent, horizontal))
            && (request.ScrollVertical is not { } vertical
                || Equal(provider.VerticalScrollPercent, vertical)),
            WinUiActionPatterns.Scroll,
            element,
            "provider did not reach the requested scroll percentage");

    private static T Provider<T>(FrameworkElement element, PatternInterface patternInterface, string pattern)
        where T : class
    {
        var peer = FrameworkElementAutomationPeer.FromElement(element)
            ?? FrameworkElementAutomationPeer.CreatePeerForElement(element)
            ?? throw Cannot(pattern, element, "no automation peer");
        return peer.GetPattern(patternInterface) as T ?? peer as T
            ?? throw Cannot(pattern, element, "provider is unavailable");
    }

    private static T? TryProvider<T>(FrameworkElement element, PatternInterface patternInterface)
        where T : class
    {
        var peer = FrameworkElementAutomationPeer.FromElement(element)
            ?? FrameworkElementAutomationPeer.CreatePeerForElement(element);
        return peer?.GetPattern(patternInterface) as T ?? peer as T;
    }

    private static ActionResult ExecuteCommand(FrameworkElement element, ActionRequest request)
    {
        var slots = WinUiCommandSlots.Discover(element).AsEnumerable();
        if (request.CommandOwner is { } owner)
        {
            slots = slots.Where(slot => string.Equals(slot.Command.DeclaringType?.Name, owner, StringComparison.Ordinal));
        }
        if (request.CommandProperty is { } property)
        {
            slots = slots.Where(slot => string.Equals(slot.Command.Name, property, StringComparison.Ordinal));
        }
        var selected = slots.ToArray();
        if (selected.Length == 0) { throw Cannot(WinUiActionPatterns.Command, element, "no matching command slot"); }
        if (selected.Length > 1)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.AmbiguousCommand,
                $"Several command slots exist on {element.GetType().Name}: {string.Join(", ", selected.Select(slot => $"{slot.Command.DeclaringType?.Name}.{slot.Command.Name}"))}.");
        }
        var slot = selected[0];
        ICommand? command;
        object? parameter;
        try
        {
            command = slot.Command.GetValue(element) as ICommand;
            parameter = request.Args is { } args
                ? slot.Parameter is { } parameterProperty
                    ? WinUiValueCodec.ConvertForSet(args, parameterProperty.PropertyType)
                    : DecodeUntypedCommandArgument(args)
                : slot.Parameter?.GetValue(element);
        }
        catch (InspectorRpcException) { throw; }
        catch (Exception exception) { throw Cannot(WinUiActionPatterns.Command, element, exception.GetType().Name); }
        if (command is null) { throw Cannot(WinUiActionPatterns.Command, element, "command is null"); }
        try
        {
            if (!command.CanExecute(parameter)) { throw Cannot(WinUiActionPatterns.Command, element, "CanExecute returned false"); }
            command.Execute(parameter);
        }
        catch (InspectorRpcException) { throw; }
        catch (Exception exception) { throw Cannot(WinUiActionPatterns.Command, element, exception.GetType().Name); }
        return new ActionResult(WinUiActionPatterns.Command, null);
    }

    private static object? DecodeUntypedCommandArgument(ValueDto value)
        => value.Kind switch
        {
            ValueKind.Null => null,
            ValueKind.String or ValueKind.Enum or ValueKind.Color => value.Text ?? string.Empty,
            ValueKind.Boolean when bool.TryParse(value.Text, out var parsed) => parsed,
            ValueKind.Number when double.TryParse(value.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                && double.IsFinite(parsed) => parsed,
            ValueKind.Unset => throw Invalid("Unset is not a command argument."),
            _ => throw new InspectorRpcException(
                InspectorErrorCode.NotSettable,
                $"Value kind '{value.Kind}' has no command-argument codec."),
        };

    private static void ValidateScrollPercent(double? percent, string name)
    {
        if (percent is { } value && (!double.IsFinite(value) || value is < 0 or > 100))
        {
            throw Invalid($"{name} must be between 0 and 100, or omitted for no scroll.");
        }
    }

    private static bool Equal(double left, double right)
        => Math.Abs(left - right) <= 0.001;

    private static void Ensure(
        bool condition,
        string pattern,
        FrameworkElement element,
        string reason)
    {
        if (!condition) { throw Cannot(pattern, element, reason); }
    }

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);

    private static InspectorRpcException Cannot(string pattern, FrameworkElement element, string reason)
        => new(
            InspectorErrorCode.CannotExecute,
            $"Pattern '{pattern}' cannot execute on {element.GetType().Name}: {reason}.");
}
