using System.ComponentModel;
using System.Windows.Input;
using XamlMcp.Protocol;

namespace XamlMcp.Wpf.Interaction;

/// <summary>One descriptor-visible WPF command and optional parameter property.</summary>
public sealed record WpfCommandSlot(PropertyDescriptor Command, PropertyDescriptor? Parameter);

/// <summary>Public <see cref="ICommand"/> property discovery for WPF controls and view elements.</summary>
public static class WpfCommandSlots
{
    /// <summary>Finds deterministic command slots without relying on WPF internals.</summary>
    public static IReadOnlyList<WpfCommandSlot> Discover(object node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var properties = TypeDescriptor.GetProperties(node)
            .Cast<PropertyDescriptor>()
            .ToArray();
        return properties
            .Where(property => typeof(ICommand).IsAssignableFrom(property.PropertyType))
            .Select(command => new WpfCommandSlot(
                command,
                properties.FirstOrDefault(parameter =>
                    string.Equals(parameter.Name, command.Name + "Parameter", StringComparison.Ordinal))))
            .OrderBy(slot => slot.Command.ComponentType.Name, StringComparer.Ordinal)
            .ThenBy(slot => slot.Command.Name, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Describes a command slot, treating throwing app code as currently disabled.</summary>
    public static CommandSlotDto Describe(object node, WpfCommandSlot slot)
    {
        var command = SafeGet(slot.Command, node) as ICommand;
        var parameter = slot.Parameter is { } descriptor ? SafeGet(descriptor, node) : null;
        var canExecute = false;
        try
        {
            canExecute = command?.CanExecute(parameter) ?? false;
        }
        catch (Exception)
        {
            // Property inspection must remain available when app-owned command code throws.
        }
        return new CommandSlotDto(
            slot.Command.ComponentType.Name,
            slot.Command.Name,
            slot.Parameter?.Name,
            canExecute);
    }

    private static object? SafeGet(PropertyDescriptor property, object node)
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
