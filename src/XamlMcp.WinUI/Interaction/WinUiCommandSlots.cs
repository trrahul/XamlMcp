using System.Reflection;
using System.Windows.Input;
using XamlMcp.Protocol;

namespace XamlMcp.WinUI.Interaction;

/// <summary>One public WinUI command property and optional parameter property.</summary>
public sealed record WinUiCommandSlot(PropertyInfo Command, PropertyInfo? Parameter);

/// <summary>Public ICommand property discovery for WinUI controls and app elements.</summary>
public static class WinUiCommandSlots
{
    /// <summary>Finds deterministic public command slots.</summary>
    public static IReadOnlyList<WinUiCommandSlot> Discover(object node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var properties = node.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public);
        return properties
            .Where(property => property.GetIndexParameters().Length == 0
                && typeof(ICommand).IsAssignableFrom(property.PropertyType))
            .Select(command => new WinUiCommandSlot(
                command,
                properties.FirstOrDefault(parameter => string.Equals(
                    parameter.Name, command.Name + "Parameter", StringComparison.Ordinal))))
            .OrderBy(slot => slot.Command.DeclaringType?.Name, StringComparer.Ordinal)
            .ThenBy(slot => slot.Command.Name, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Describes one command slot without allowing app code to break inspection.</summary>
    public static CommandSlotDto Describe(object node, WinUiCommandSlot slot)
    {
        var command = SafeGet(slot.Command, node) as ICommand;
        var parameter = slot.Parameter is { } property ? SafeGet(property, node) : null;
        var canExecute = false;
        try { canExecute = command?.CanExecute(parameter) ?? false; }
        catch (Exception) { }
        return new CommandSlotDto(
            slot.Command.DeclaringType?.Name ?? node.GetType().Name,
            slot.Command.Name,
            slot.Parameter?.Name,
            canExecute);
    }

    private static object? SafeGet(PropertyInfo property, object node)
    {
        try { return property.GetValue(node); }
        catch (Exception) { return null; }
    }
}
