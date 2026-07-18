using System.Linq;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Diagnostics;
using XamlMcp.Avalonia.Interaction;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Values;

/// <summary>Property enumeration and set-prop mutation for one node.</summary>
public sealed class PropertyService(NodeRegistry nodes)
{
    /// <summary>Executes one getProps read. UI thread only.</summary>
    /// <exception cref="InspectorRpcException">Stale snapshot or unresolvable node.</exception>
    public PropsResult GetProps(PropsRequest request)
    {
        var node = nodes.Resolve(request.Ref);
        var properties = CollectProperties(node);

        var rows = new List<PropertyInfoDto>(properties.Count);
        foreach (var property in properties)
        {
            if (request.Filter is { Length: > 0 } filter
                && property.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
            {
                continue;
            }

            rows.Add(BuildRow(node, property));
        }

        rows.Sort(static (a, b) =>
        {
            var byOwner = string.CompareOrdinal(a.OwnerType, b.OwnerType);
            return byOwner != 0 ? byOwner : string.CompareOrdinal(a.Name, b.Name);
        });

        var (patterns, commandSlots) = node is Control control
            ? DiscoverPatternsAndCommandSlots(control)
            : ([], []);

        return new PropsResult(rows, patterns, commandSlots);
    }

    // Per-node automation patterns + command slots, surfaced through props so a caller can
    // discover what invokeAction supports before calling it; non-Control nodes report empty lists.
    private static (IReadOnlyList<string> Patterns, IReadOnlyList<CommandSlotDto> CommandSlots)
        DiscoverPatternsAndCommandSlots(Control control)
    {
        var peer = ControlAutomationPeer.CreatePeerForElement(control);
        var patterns = new List<string>();
        foreach (var (isSupported, verbs) in ActionPatterns.ProviderVerbs)
        {
            if (isSupported(peer))
            {
                patterns.AddRange(verbs);
            }
        }

        var slots = CommandSlots.Discover(control);
        var slotDtos = slots.Select(slot => CommandSlots.Describe(control, slot)).ToList();
        if (slotDtos.Count > 0)
        {
            patterns.Add(ActionPatterns.Command);
        }

        return (patterns, slotDtos);
    }

    /// <summary>Executes one setProp write. UI thread only.</summary>
    /// <exception cref="InspectorRpcException">Stale Ref, no/ambiguous property match, unconvertible value, or read-only.</exception>
    public SetPropResult SetProp(SetPropRequest request)
    {
        var node = nodes.Resolve(request.Ref);
        var property = ResolveProperty(node, request.Owner, request.Name);

        if (property.IsReadOnly)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.NotSettable, $"property '{property.Name}' is read-only");
        }

        if (request.Value.Kind == ValueKind.Unset)
        {
            // Restores style/inherited precedence instead of pinning a local value forever -
            // ConvertForSet must never see Unset (it asserts on that itself).
            Mutate(property, () => node.ClearValue(property));
        }
        else
        {
            var converted = ValueCodec.ConvertForSet(request.Value, property.PropertyType);
            Mutate(property, () => node.SetValue(property, converted));
        }

        return new SetPropResult(ValueCodec.Encode(node.GetValue(property)), GetPriority(node, property));
    }

    // A conversion that succeeds can still fail Avalonia's own property validation (e.g. a negative
    // Width throwing from AvaloniaObject.SetValue) - that must surface as InvalidQuery, not an unhandled error.
    private static void Mutate(AvaloniaProperty property, Action mutate)
    {
        try
        {
            mutate();
        }
        catch (Exception ex) when (ex is not InspectorRpcException)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, $"set failed for '{property.Name}': {ex.Message}");
        }
    }

    // Resolves a property by Name (ordinal), disambiguating same-named distinct properties
    // (different owners) via Owner - the same AvaloniaProperty surfacing once after dedupe (e.g. via AddOwner) is not ambiguity.
    private static AvaloniaProperty ResolveProperty(AvaloniaObject node, string? owner, string name)
    {
        var candidates = CollectProperties(node)
            .Where(property => string.Equals(property.Name, name, StringComparison.Ordinal))
            .ToList();

        if (owner is not null)
        {
            candidates = candidates
                .Where(property => string.Equals(property.OwnerType.Name, owner, StringComparison.Ordinal))
                .ToList();
        }

        if (candidates.Count == 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, $"no property '{name}' on {node.GetType().Name}");
        }

        if (candidates.Count > 1)
        {
            var owners = candidates
                .Select(property => property.OwnerType.Name)
                .OrderBy(ownerName => ownerName, StringComparer.Ordinal);
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"property '{name}' is ambiguous - specify owner: {string.Join(", ", owners)}");
        }

        return candidates[0];
    }

    // GetRegistered/GetRegisteredAttached each already walk the full base-type chain and cache
    // their result - call each exactly once and union + dedupe by reference rather than re-walking base types ourselves.
    private static List<AvaloniaProperty> CollectProperties(AvaloniaObject node)
    {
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

        return properties;
    }

    private static PropertyInfoDto BuildRow(AvaloniaObject node, AvaloniaProperty property)
        => new(
            OwnerType: property.OwnerType.Name,
            Name: property.Name,
            PropertyType: property.PropertyType.Name,
            Value: GetValue(node, property),
            Priority: GetPriority(node, property),
            IsReadOnly: property.IsReadOnly);

    private static ValueDto GetValue(AvaloniaObject node, AvaloniaProperty property)
    {
        try
        {
            return ValueCodec.Encode(node.GetValue(property));
        }
        catch (Exception ex)
        {
            // A direct property's getter is caller-supplied code and can throw - degrade this row
            // rather than aborting the whole getProps read.
            return new ValueDto(
                ValueKind.Complex, null, property.PropertyType.Name, $"<{ex.GetType().Name} in getter>", false);
        }
    }

    private static string GetPriority(AvaloniaObject node, AvaloniaProperty property)
    {
        try
        {
            // GetDiagnostic is public on both lines and returns the resolved AvaloniaPropertyValue
            // (Value/Priority/IsOverriddenCurrentValue).
            var diagnostic = node.GetDiagnostic(property);
            return diagnostic.Priority == BindingPriority.Unset ? "Unset" : diagnostic.Priority.ToString();
        }
        catch (Exception)
        {
            // An unset/inapplicable property can throw out of GetDiagnostic instead of cleanly
            // reporting BindingPriority.Unset - degrade to "Unset" either way.
            return "Unset";
        }
    }
}
