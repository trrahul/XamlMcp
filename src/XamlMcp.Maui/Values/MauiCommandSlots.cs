using System.Reflection;
using System.Windows.Input;
using XamlMcp.Protocol;

namespace XamlMcp.Maui.Values;

internal sealed record MauiCommandSlot(PropertyInfo Command, PropertyInfo? Parameter);

internal static class MauiCommandSlots
{
    public static IReadOnlyList<MauiCommandSlot> Discover(object node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var properties = node.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance);
        return properties
            .Where(property => property.CanRead
                && typeof(ICommand).IsAssignableFrom(property.PropertyType))
            .Select(command => new MauiCommandSlot(
                command,
                properties.FirstOrDefault(parameter => parameter.CanRead && string.Equals(
                    parameter.Name,
                    command.Name + "Parameter",
                    StringComparison.Ordinal))))
            .OrderBy(slot => slot.Command.DeclaringType?.Name, StringComparer.Ordinal)
            .ThenBy(slot => slot.Command.Name, StringComparer.Ordinal)
            .ToArray();
    }

    public static CommandSlotDto Describe(object node, MauiCommandSlot slot)
    {
        var command = SafeGet(slot.Command, node) as ICommand;
        var parameter = slot.Parameter is null ? null : SafeGet(slot.Parameter, node);
        var canExecute = false;
        try
        {
            canExecute = command?.CanExecute(parameter) ?? false;
        }
        catch (Exception)
        {
            // App command failures must not break property inspection.
        }
        return new CommandSlotDto(
            slot.Command.DeclaringType?.Name ?? node.GetType().Name,
            slot.Command.Name,
            slot.Parameter?.Name,
            canExecute);
    }

    public static object? SafeGet(PropertyInfo property, object node)
    {
        try
        {
            return property.GetValue(node);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
