using System.Windows.Input;
using Avalonia;
using XamlMcp.Protocol;

namespace XamlMcp.Avalonia.Interaction;

/// <summary>§8.3: command-slot discovery shared between <c>invokeAction</c>'s <c>command</c>
/// pattern and <c>props</c>' <c>CommandSlots</c> listing — every <c>ICommand</c>-typed
/// registered property on a node, each paired with its optional same-owner
/// <c>&lt;Name&gt;Parameter</c> sibling (e.g. <c>Command</c> pairs with <c>CommandParameter</c>).</summary>
public static class CommandSlots
{
    /// <summary>
    /// Enumerates every ICommand-typed property registered on <paramref name="node"/> (own +
    /// attached, deduplicated by reference), each paired with the property of the same owner
    /// named <c>&lt;Name&gt;Parameter</c> when one is registered.
    /// </summary>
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

    /// <summary>Describes one command slot for the wire, including its live <c>CanExecute</c>
    /// against the node's current bound parameter value (or null when there is no parameter
    /// slot).</summary>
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
