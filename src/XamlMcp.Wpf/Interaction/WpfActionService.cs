using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Nodes;
using XamlMcp.Wpf.Values;

namespace XamlMcp.Wpf.Interaction;

/// <summary>WPF semantic actions through public UI Automation providers and command descriptors.</summary>
public sealed class WpfActionService(WpfNodeRegistry nodes)
{
    /// <summary>Executes one semantic action on the owning UI thread.</summary>
    public ActionResult InvokeAction(ActionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var element = nodes.Resolve(request.Ref);

        if (request.Pattern == WpfActionPatterns.Command)
        {
            return ExecuteCommand(element, request);
        }
        if (request.Pattern is not (
            WpfActionPatterns.Invoke
            or WpfActionPatterns.Toggle
            or WpfActionPatterns.Value
            or WpfActionPatterns.RangeValue
            or WpfActionPatterns.Expand
            or WpfActionPatterns.Collapse
            or WpfActionPatterns.Select
            or WpfActionPatterns.AddToSelection
            or WpfActionPatterns.RemoveFromSelection
            or WpfActionPatterns.Scroll))
        {
            throw Invalid($"Unknown action pattern '{request.Pattern}'.");
        }
        if (request.Pattern == WpfActionPatterns.Scroll)
        {
            ValidateScrollPercent(request.ScrollHorizontal, "scrollHorizontal");
            ValidateScrollPercent(request.ScrollVertical, "scrollVertical");
        }

        var peer = WpfActionPatterns.CreatePeer(element)
            ?? throw Cannot(request.Pattern, element, "no automation peer");
        try
        {
            return request.Pattern switch
            {
                WpfActionPatterns.Invoke => Invoke(peer, element),
                WpfActionPatterns.Toggle => Toggle(peer, element),
                WpfActionPatterns.Value => SetTextValue(peer, element, request),
                WpfActionPatterns.RangeValue => SetRangeValue(peer, element, request),
                WpfActionPatterns.Expand => ExpandCollapse(peer, element, expand: true),
                WpfActionPatterns.Collapse => ExpandCollapse(peer, element, expand: false),
                WpfActionPatterns.Select or WpfActionPatterns.AddToSelection
                    or WpfActionPatterns.RemoveFromSelection
                    => SelectionItem(peer, element, request.Pattern),
                WpfActionPatterns.Scroll => Scroll(peer, element, request),
                _ => throw Invalid($"Unknown action pattern '{request.Pattern}'."),
            };
        }
        catch (InspectorRpcException)
        {
            throw;
        }
        catch (Exception exception) when (exception is InvalidOperationException
            or ElementNotEnabledException
            or ArgumentException)
        {
            throw Cannot(request.Pattern, element, exception.GetType().Name);
        }
    }

    private static ActionResult Invoke(AutomationPeer peer, DependencyObject element)
    {
        Provider<IInvokeProvider>(peer, element, PatternInterface.Invoke, WpfActionPatterns.Invoke).Invoke();
        return new ActionResult(WpfActionPatterns.Invoke, null);
    }

    private static ActionResult Toggle(AutomationPeer peer, DependencyObject element)
    {
        var provider = Provider<IToggleProvider>(peer, element, PatternInterface.Toggle, WpfActionPatterns.Toggle);
        provider.Toggle();
        return new ActionResult(WpfActionPatterns.Toggle, WpfValueCodec.Encode(provider.ToggleState));
    }

    private static ActionResult SetTextValue(
        AutomationPeer peer,
        DependencyObject element,
        ActionRequest request)
    {
        var provider = Provider<IValueProvider>(peer, element, PatternInterface.Value, WpfActionPatterns.Value);
        if (provider.IsReadOnly)
        {
            throw Cannot(WpfActionPatterns.Value, element, "provider is read-only");
        }
        var requested = request.Args?.Text ?? "";
        var before = EffectiveTextValue(element, provider);
        provider.SetValue(requested);
        var after = EffectiveTextValue(element, provider);
        if (!string.Equals(requested, before, StringComparison.Ordinal)
            && string.Equals(after, before, StringComparison.Ordinal))
        {
            throw Cannot(WpfActionPatterns.Value, element, "provider did not change value");
        }
        return new ActionResult(WpfActionPatterns.Value, WpfValueCodec.Encode(provider.Value));
    }

    private static string EffectiveTextValue(DependencyObject element, IValueProvider provider)
        => element switch
        {
            PasswordBox passwordBox => passwordBox.Password,
            TextBox textBox => textBox.Text,
            ComboBox comboBox => comboBox.Text,
            DatePicker datePicker => datePicker.Text,
            _ => provider.Value,
        };

    private static ActionResult SetRangeValue(
        AutomationPeer peer,
        DependencyObject element,
        ActionRequest request)
    {
        if (!double.TryParse(request.Args?.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            || !double.IsFinite(value))
        {
            throw Invalid($"rangeValue requires finite numeric Args.Text; got '{request.Args?.Text}'.");
        }
        var provider = Provider<IRangeValueProvider>(
            peer, element, PatternInterface.RangeValue, WpfActionPatterns.RangeValue);
        if (provider.IsReadOnly)
        {
            throw Cannot(WpfActionPatterns.RangeValue, element, "provider is read-only");
        }
        if (value < provider.Minimum || value > provider.Maximum)
        {
            throw Invalid($"rangeValue {value} is outside [{provider.Minimum}, {provider.Maximum}].");
        }
        provider.SetValue(value);
        return new ActionResult(WpfActionPatterns.RangeValue, WpfValueCodec.Encode(provider.Value));
    }

    private static ActionResult ExpandCollapse(
        AutomationPeer peer,
        DependencyObject element,
        bool expand)
    {
        var pattern = expand ? WpfActionPatterns.Expand : WpfActionPatterns.Collapse;
        var provider = Provider<IExpandCollapseProvider>(
            peer, element, PatternInterface.ExpandCollapse, pattern);
        if (expand)
        {
            provider.Expand();
        }
        else
        {
            provider.Collapse();
        }
        return new ActionResult(pattern, WpfValueCodec.Encode(provider.ExpandCollapseState));
    }

    private static ActionResult SelectionItem(
        AutomationPeer peer,
        DependencyObject element,
        string pattern)
    {
        var provider = Provider<ISelectionItemProvider>(
            peer, element, PatternInterface.SelectionItem, pattern);
        if (pattern == WpfActionPatterns.Select)
        {
            provider.Select();
        }
        else if (pattern == WpfActionPatterns.AddToSelection)
        {
            provider.AddToSelection();
        }
        else
        {
            provider.RemoveFromSelection();
        }
        return new ActionResult(pattern, WpfValueCodec.Encode(provider.IsSelected));
    }

    private static ActionResult Scroll(
        AutomationPeer peer,
        DependencyObject element,
        ActionRequest request)
    {
        var provider = Provider<IScrollProvider>(
            peer, element, PatternInterface.Scroll, WpfActionPatterns.Scroll);
        provider.SetScrollPercent(request.ScrollHorizontal ?? -1, request.ScrollVertical ?? -1);
        (element as UIElement)?.UpdateLayout();
        return new ActionResult(WpfActionPatterns.Scroll, null);
    }

    private static T Provider<T>(
        AutomationPeer peer,
        DependencyObject element,
        PatternInterface patternInterface,
        string pattern)
        where T : class
        => peer.GetPattern(patternInterface) as T
            ?? throw Cannot(pattern, element, "provider is unavailable");

    private static ActionResult ExecuteCommand(DependencyObject element, ActionRequest request)
    {
        var slots = WpfCommandSlots.Discover(element).AsEnumerable();
        if (request.CommandOwner is { } owner)
        {
            slots = slots.Where(slot => string.Equals(
                slot.Command.ComponentType.Name, owner, StringComparison.Ordinal));
        }
        if (request.CommandProperty is { } property)
        {
            slots = slots.Where(slot => string.Equals(
                slot.Command.Name, property, StringComparison.Ordinal));
        }
        var selected = slots.ToArray();
        if (selected.Length == 0)
        {
            throw Cannot(WpfActionPatterns.Command, element, "no matching command slot");
        }
        if (selected.Length > 1)
        {
            var names = selected.Select(slot =>
                $"{slot.Command.ComponentType.Name}.{slot.Command.Name}");
            throw new InspectorRpcException(
                InspectorErrorCode.AmbiguousCommand,
                $"Several command slots exist on {element.GetType().Name}: {string.Join(", ", names)}.");
        }

        var slot = selected[0];
        ICommand? command;
        try
        {
            command = slot.Command.GetValue(element) as ICommand;
        }
        catch (Exception exception)
        {
            throw Cannot(WpfActionPatterns.Command, element, exception.GetType().Name);
        }
        if (command is null)
        {
            throw Cannot(WpfActionPatterns.Command, element, "command is null");
        }
        object? parameter;
        if (request.Args is { } args)
        {
            parameter = slot.Parameter is { } parameterProperty
                ? WpfValueCodec.ConvertForSet(args, parameterProperty.PropertyType)
                : DecodeUntypedCommandArgument(args);
        }
        else
        {
            try
            {
                parameter = slot.Parameter?.GetValue(element);
            }
            catch (Exception exception)
            {
                throw Cannot(WpfActionPatterns.Command, element, exception.GetType().Name);
            }
        }
        try
        {
            if (!command.CanExecute(parameter))
            {
                throw Cannot(WpfActionPatterns.Command, element, "CanExecute returned false");
            }
            command.Execute(parameter);
        }
        catch (InspectorRpcException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw Cannot(WpfActionPatterns.Command, element, exception.GetType().Name);
        }
        return new ActionResult(WpfActionPatterns.Command, null);
    }

    private static object? DecodeUntypedCommandArgument(ValueDto value)
        => value.Kind switch
        {
            ValueKind.Null => null,
            ValueKind.String or ValueKind.Enum or ValueKind.Color => value.Text ?? "",
            ValueKind.Boolean when bool.TryParse(value.Text, out var parsed) => parsed,
            ValueKind.Number when double.TryParse(
                value.Text,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var parsed) && double.IsFinite(parsed) => parsed,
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

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);

    private static InspectorRpcException Cannot(
        string pattern,
        DependencyObject element,
        string reason)
        => new(
            InspectorErrorCode.CannotExecute,
            $"Pattern '{pattern}' cannot execute on {element.GetType().Name}: {reason}.");
}
