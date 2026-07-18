using System.Windows.Input;
using Avalonia;
using XamlMcp.Protocol;

namespace XamlMcp.Avalonia.Interaction;

/// <summary>Command-slot discovery shared by invokeAction's command pattern and the props listing.</summary>
public static class CommandSlots
{
    /// <summary>Enumerates the node's ICommand properties, each paired with its NameParameter property if any.</summary>
    public static IReadOnlyList<(AvaloniaProperty Command, AvaloniaProperty? Parameter)> Discover(
        AvaloniaObject node)
    {
        // AvaloniaPropertyRegistry.Instance.GetRegistered(AvaloniaObject) and
        // .GetRegisteredAttached(Type) each walk the full base-type chain internally and cache
        // their result (verified fact, both 11.x/12.x) - call each exactly once, matching
        // PropertyService.CollectProperties' convention.
        var registered = AvaloniaPropertyRegistry.Instance.GetRegistered(node);
        var attached = AvaloniaPropertyRegistry.Instance.GetRegisteredAttached(node.GetType());

        var properties = new List<AvaloniaProperty>(registered.Count + attached.Count);
        properties.AddRange(registered);
        foreach (var property in attached)
        {
            if (!properties.Contains(property))
            {
                properties.Add(property);
            }
        }

        var slots = new List<(AvaloniaProperty Command, AvaloniaProperty? Parameter)>();
        foreach (var property in properties)
        {
            if (!typeof(ICommand).IsAssignableFrom(property.PropertyType))
            {
                continue;
            }

            var parameter = properties.Find(candidate =>
                candidate.OwnerType == property.OwnerType
                && string.Equals(candidate.Name, property.Name + "Parameter", StringComparison.Ordinal));
            slots.Add((property, parameter));
        }

        return slots;
    }

    /// <summary>Describes one command slot for the wire, including its live CanExecute result.</summary>
    public static CommandSlotDto Describe(
        AvaloniaObject node, (AvaloniaProperty Command, AvaloniaProperty? Parameter) slot)
    {
        var command = (ICommand?)node.GetValue(slot.Command);
        var parameter = slot.Parameter is { } parameterProperty ? node.GetValue(parameterProperty) : null;

        // App-owned code: a throwing CanExecute must not abort props enumeration - report the
        // slot as not currently executable (the M2 SafeValueText principle applied to commands).
        bool canExecute;
        try
        {
            canExecute = command?.CanExecute(parameter) ?? false;
        }
        catch (Exception)
        {
            canExecute = false;
        }

        return new CommandSlotDto(
            slot.Command.OwnerType.Name, slot.Command.Name, slot.Parameter?.Name, canExecute);
    }
}
