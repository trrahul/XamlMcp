using System.Globalization;
using System.Windows.Input;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Values;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Interaction;

/// <summary>Implements the invokeAction RPC via automation-pattern invocation, plus the command pattern.</summary>
public sealed class ActionService(NodeRegistry nodes)
{
    /// <summary>Executes one action and reports its resulting state, if any. UI thread only.</summary>
    /// <exception cref="InspectorRpcException">Stale Ref, non-Control node, unknown/unsupported pattern, or an ambiguous command.</exception>
    public ActionResult InvokeAction(ActionRequest request)
    {
        var node = nodes.Resolve(request.Ref);
        var control = node as Control
            ?? throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, $"node {node.GetType().Name} is not a Control");

        if (request.Pattern == ActionPatterns.Command)
        {
            return ExecuteCommand(control, request);
        }

        var peer = ControlAutomationPeer.CreatePeerForElement(control);
        return request.Pattern switch
        {
            ActionPatterns.Invoke => Invoke(peer, control),
            ActionPatterns.Toggle => Toggle(peer, control),
            ActionPatterns.Value => SetTextValue(peer, control, request),
            ActionPatterns.RangeValue => SetRangeValue(peer, control, request),
            ActionPatterns.Expand => ExpandCollapse(peer, control, expand: true),
            ActionPatterns.Collapse => ExpandCollapse(peer, control, expand: false),
            ActionPatterns.Select or ActionPatterns.AddToSelection or ActionPatterns.RemoveFromSelection
                => SelectionItem(peer, control, request.Pattern),
            ActionPatterns.Scroll => Scroll(peer, control, request),
            _ => throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, $"Unknown action pattern '{request.Pattern}'."),
        };
    }

    private static ActionResult Invoke(AutomationPeer peer, Control control)
    {
        var provider = RequireProvider<IInvokeProvider>(peer, control, ActionPatterns.Invoke);
        provider.Invoke();
        return new ActionResult(ActionPatterns.Invoke, null);
    }

    private static ActionResult Toggle(AutomationPeer peer, Control control)
    {
        var provider = RequireProvider<IToggleProvider>(peer, control, ActionPatterns.Toggle);
        provider.Toggle();
        return new ActionResult(ActionPatterns.Toggle, ValueCodec.Encode(provider.ToggleState));
    }

    private static ActionResult SetTextValue(AutomationPeer peer, Control control, ActionRequest request)
    {
        var provider = RequireProvider<IValueProvider>(peer, control, ActionPatterns.Value);
        if (provider.IsReadOnly)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.CannotExecute, $"value is read-only on {control.GetType().Name}");
        }

        provider.SetValue(request.Args?.Text);
        return new ActionResult(ActionPatterns.Value, ValueCodec.Encode(provider.Value));
    }

    private static ActionResult SetRangeValue(AutomationPeer peer, Control control, ActionRequest request)
    {
        var provider = RequireProvider<IRangeValueProvider>(peer, control, ActionPatterns.RangeValue);
        if (!double.TryParse(
                request.Args?.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"rangeValue requires a numeric Args.Text; got '{request.Args?.Text}'.");
        }

        // A peer can advertise the provider yet be read-only (ProgressBarAutomationPeer, whose
        // SetValue throws InvalidOperationException on both lines) - report typed, don't leak.
        if (provider.IsReadOnly)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.CannotExecute, $"rangeValue is read-only on {control.GetType().Name}");
        }

        provider.SetValue(value);
        return new ActionResult(ActionPatterns.RangeValue, ValueCodec.Encode(provider.Value));
    }

    private static ActionResult ExpandCollapse(AutomationPeer peer, Control control, bool expand)
    {
        var pattern = expand ? ActionPatterns.Expand : ActionPatterns.Collapse;
        var provider = RequireProvider<IExpandCollapseProvider>(peer, control, pattern);
        if (expand)
        {
            provider.Expand();
        }
        else
        {
            provider.Collapse();
        }

        return new ActionResult(pattern, ValueCodec.Encode(provider.ExpandCollapseState));
    }

    private static ActionResult SelectionItem(AutomationPeer peer, Control control, string pattern)
    {
        var provider = RequireProvider<ISelectionItemProvider>(peer, control, pattern);
        switch (pattern)
        {
            case ActionPatterns.Select:
                provider.Select();
                break;
            case ActionPatterns.AddToSelection:
                provider.AddToSelection();
                break;
            default:
                provider.RemoveFromSelection();
                break;
        }

        return new ActionResult(pattern, ValueCodec.Encode(provider.IsSelected));
    }

    private static ActionResult Scroll(AutomationPeer peer, Control control, ActionRequest request)
    {
        // Validate before the provider lookup so a bad percent is deterministically InvalidQuery
        // (the provider itself throws ArgumentOutOfRangeException - an untyped internal error).
        ValidateScrollPercent(request.ScrollHorizontal, "scrollHorizontal");
        ValidateScrollPercent(request.ScrollVertical, "scrollVertical");

        var provider = RequireProvider<IScrollProvider>(peer, control, ActionPatterns.Scroll);

        // Upstream Avalonia gap (both the 11.3.18 and 12.x lines - see
        // _reference/Avalonia{-11}/src/Avalonia.Controls/Automation/Peers/
        // ItemsControlAutomationPeer.cs): VerticallyScrollable/HorizontallyScrollable/Scroll/
        // SetScrollPercent all read a private _scroller field that only the class's own
        // (never-called) Scroller property would populate, so scroll is a silent no-op for every
        // ItemsControl-backed peer (ListBox, TreeView, ComboBox's popup list, ...) regardless of
        // whether the control is actually scrollable. props still advertises the pattern (the
        // type-level GetProvider<IScrollProvider> check is correct - the interface IS
        // implemented), matching ControlPatternMatrixTests' pins; only the functional dispatch
        // path needs this guard so the RPC reports a typed error instead of doing nothing.
        if (peer is ItemsControlAutomationPeer)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.CannotExecute,
                $"scroll cannot execute on {control.GetType().Name}: ItemsControlAutomationPeer " +
                "does not forward scroll to its inner ScrollViewer (upstream Avalonia gap); use " +
                "input wheel instead.");
        }

        try
        {
            // -1 is UIA's "no scroll" sentinel for the axis that should not move.
            provider.SetScrollPercent(request.ScrollHorizontal ?? -1, request.ScrollVertical ?? -1);
        }
        catch (InvalidOperationException ex)
        {
            // ScrollViewerAutomationPeer throws this for a non-scrollable axis. Type name only:
            // app-defined peers can put sensitive text in exception messages, which must not cross the wire.
            throw new InspectorRpcException(
                InspectorErrorCode.CannotExecute,
                $"scroll cannot execute on {control.GetType().Name}: {ex.GetType().Name}");
        }

        return new ActionResult(ActionPatterns.Scroll, null);
    }

    private static void ValidateScrollPercent(double? percent, string name)
    {
        if (percent is { } value && value is not (>= 0 and <= 100))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"{name} must be between 0 and 100 (or omitted for no scroll); got {value}.");
        }
    }

    private static T RequireProvider<T>(AutomationPeer peer, Control control, string pattern)
        where T : class
        => peer.GetProvider<T>()
            ?? throw new InspectorRpcException(
                InspectorErrorCode.CannotExecute,
                $"pattern '{pattern}' is unsupported on {control.GetType().Name}");

    // Command-slot identity is Owner.Property, matching CommandSlotDto's wire shape and the
    // AmbiguousCommand message contract.
    private static ActionResult ExecuteCommand(Control control, ActionRequest request)
    {
        var slots = CommandSlots.Discover(control);

        if (request.CommandOwner is { } owner)
        {
            slots = slots
                .Where(slot => string.Equals(slot.Command.OwnerType.Name, owner, StringComparison.Ordinal))
                .ToList();
        }

        if (request.CommandProperty is { } property)
        {
            slots = slots
                .Where(slot => string.Equals(slot.Command.Name, property, StringComparison.Ordinal))
                .ToList();
        }

        if (slots.Count == 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.CannotExecute, $"no command slot on {control.GetType().Name}");
        }

        if (slots.Count > 1)
        {
            var names = slots.Select(slot => $"{slot.Command.OwnerType.Name}.{slot.Command.Name}");
            throw new InspectorRpcException(
                InspectorErrorCode.AmbiguousCommand,
                $"several command slots on {control.GetType().Name}: {string.Join(", ", names)}");
        }

        var slot = slots[0];
        var command = (ICommand?)control.GetValue(slot.Command);
        if (command is null)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.CannotExecute,
                $"{slot.Command.OwnerType.Name}.{slot.Command.Name} is null on {control.GetType().Name}");
        }

        var parameter = request.Args is { } args
            ? args.Text
            : slot.Parameter is { } parameterProperty ? control.GetValue(parameterProperty) : null;

        // App-owned code: a throwing CanExecute must surface typed, not abort the RPC session
        // with an internal error.
        bool canExecute;
        try
        {
            canExecute = command.CanExecute(parameter);
        }
        catch (Exception ex)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.CannotExecute,
                $"CanExecute threw for {slot.Command.OwnerType.Name}.{slot.Command.Name}: {ex.GetType().Name}");
        }

        if (!canExecute)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.CannotExecute,
                $"CanExecute returned false for {slot.Command.OwnerType.Name}.{slot.Command.Name}");
        }

        command.Execute(parameter);
        return new ActionResult(ActionPatterns.Command, null);
    }
}
