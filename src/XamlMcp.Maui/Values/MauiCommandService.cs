using System.Globalization;
using System.Windows.Input;
using XamlMcp.Maui.Nodes;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Maui.Values;

/// <summary>Executes public MAUI command properties and no native action patterns.</summary>
public sealed class MauiCommandService(MauiNodeRegistry nodes)
{
    /// <summary>Executes the command pattern on a logical node.</summary>
    public ActionResult InvokeAction(ActionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var node = nodes.Resolve(request.Ref);
        if (!string.Equals(request.Pattern, "command", StringComparison.Ordinal))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.UnsupportedCapability,
                $"MAUI action pattern '{request.Pattern}' is unavailable.");
        }

        var slots = MauiCommandSlots.Discover(node).AsEnumerable();
        if (request.CommandOwner is { } owner)
        {
            slots = slots.Where(slot => string.Equals(
                slot.Command.DeclaringType?.Name,
                owner,
                StringComparison.Ordinal));
        }
        if (request.CommandProperty is { } property)
        {
            slots = slots.Where(slot => string.Equals(
                slot.Command.Name,
                property,
                StringComparison.Ordinal));
        }

        var selected = slots.ToArray();
        if (selected.Length == 0)
        {
            throw Cannot(node, "no matching command slot");
        }
        if (selected.Length > 1)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.AmbiguousCommand,
                $"Several command slots exist on {node.GetType().Name}: "
                + string.Join(", ", selected.Select(slot =>
                    $"{slot.Command.DeclaringType?.Name}.{slot.Command.Name}")));
        }

        var slot = selected[0];
        if (MauiCommandSlots.SafeGet(slot.Command, node) is not ICommand command)
        {
            throw Cannot(node, "command is null or unreadable");
        }
        object? parameter;
        if (request.Args is { } args)
        {
            parameter = slot.Parameter is { PropertyType: not null } parameterProperty
                && parameterProperty.PropertyType != typeof(object)
                ? MauiValueCodec.ConvertForSet(args, parameterProperty.PropertyType)
                : DecodeUntyped(args);
        }
        else
        {
            parameter = slot.Parameter is null
                ? null
                : MauiCommandSlots.SafeGet(slot.Parameter, node);
        }

        try
        {
            if (!command.CanExecute(parameter))
            {
                throw Cannot(node, "CanExecute returned false");
            }
            command.Execute(parameter);
        }
        catch (InspectorRpcException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw Cannot(node, exception.GetType().Name);
        }

        return new ActionResult("command", null);
    }

    private static object? DecodeUntyped(ValueDto value)
        => value.Kind switch
        {
            ValueKind.Null => null,
            ValueKind.String or ValueKind.Enum or ValueKind.Color => value.Text ?? string.Empty,
            ValueKind.Boolean when bool.TryParse(value.Text, out var boolean) => boolean,
            ValueKind.Number when double.TryParse(
                value.Text,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var number) && double.IsFinite(number) => number,
            ValueKind.Unset => throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                "Unset is not a command argument."),
            _ => throw new InspectorRpcException(
                InspectorErrorCode.NotSettable,
                $"Value kind '{value.Kind}' has no command-argument codec."),
        };

    private static InspectorRpcException Cannot(object node, string reason)
        => new(
            InspectorErrorCode.CannotExecute,
            $"Pattern 'command' cannot execute on {node.GetType().Name}: {reason}.");
}
