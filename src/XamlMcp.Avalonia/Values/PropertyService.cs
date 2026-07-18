using System.Linq;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Diagnostics;
using XamlMcp.Avalonia.Interaction;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Values;

/// <summary>§7.1: property enumeration + set-prop mutation for one node.</summary>
public sealed class PropertyService(NodeRegistry nodes)
{
    /// <summary>Executes one getProps read. UI thread only.</summary>
    /// <exception cref="InspectorRpcException">
    /// Staleness codes from <see cref="NodeRegistry.Resolve"/> if <c>request.Ref</c> targets a
    /// snapshot/node that is no longer current.
    /// </exception>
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

    // §8.3: per-node automation patterns + command slots, surfaced through props so a caller can
    // discover what invokeAction supports before calling it. Non-Control nodes (nothing
    // ControlAutomationPeer can wrap) report empty lists.
    private static (IReadOnlyList<string> Patterns, IReadOnlyList<CommandSlotDto> CommandSlots)
        DiscoverPatternsAndCommandSlots(Control control)
    {
        var peer = ControlAutomationPeer.CreatePeerForElement(control);
        var patterns = new List<string>();
        if (peer.GetProvider<IInvokeProvider>() is not null)
        {
            patterns.Add("invoke");
        }

        if (peer.GetProvider<IToggleProvider>() is not null)
        {
            patterns.Add("toggle");
        }

        if (peer.GetProvider<IValueProvider>() is not null)
        {
            patterns.Add("value");
        }

        if (peer.GetProvider<IRangeValueProvider>() is not null)
        {
            patterns.Add("rangeValue");
        }

        if (peer.GetProvider<IExpandCollapseProvider>() is not null)
        {
            patterns.Add("expandCollapse");
        }

        if (peer.GetProvider<ISelectionItemProvider>() is not null)
        {
            patterns.Add("selectionItem");
        }

        if (peer.GetProvider<IScrollProvider>() is not null)
        {
            patterns.Add("scroll");
        }

        var slots = CommandSlots.Discover(control);
        var slotDtos = slots.Select(slot => CommandSlots.Describe(control, slot)).ToList();
        if (slotDtos.Count > 0)
        {
            patterns.Add("command");
        }

        return (patterns, slotDtos);
    }

    /// <summary>Executes one setProp write: resolve → identity → read-only guard → convert/clear
    /// → report. UI thread only.</summary>
    /// <exception cref="InspectorRpcException">
    /// Staleness codes from <see cref="NodeRegistry.Resolve"/>; <see cref="InspectorErrorCode.InvalidQuery"/>
    /// if no property (or several distinct properties without a disambiguating <c>Owner</c>)
    /// matches <c>request.Name</c>, or if the value's text fails to convert;
    /// <see cref="InspectorErrorCode.NotSettable"/> if the property is read-only or its value kind
    /// has no mutation codec (see <see cref="ValueCodec.ConvertForSet"/>).
    /// </exception>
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
            // Restores style/inherited precedence instead of pinning a local value forever
            // (design §7.1) - ConvertForSet must never see Unset (it asserts on that itself).
            Mutate(property, () => node.ClearValue(property));
        }
        else
        {
            var converted = ValueCodec.ConvertForSet(request.Value, property.PropertyType);
            Mutate(property, () => node.SetValue(property, converted));
        }

        return new SetPropResult(ValueCodec.Encode(node.GetValue(property)), GetPriority(node, property));
    }

    // A conversion that succeeds can still fail Avalonia's own property validation (e.g. a
    // negative Width - Layoutable.WidthProperty's validate callback throws ArgumentException from
    // AvaloniaObject.SetValue) - that must surface as InvalidQuery, not an unhandled internal
    // error, matching every other post-conversion wire failure in this method (finding fix).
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

    // Resolves a single AvaloniaProperty by Name (ordinal) among the Task 2 union enumeration,
    // disambiguating same-named DISTINCT properties (different owners) via Owner (OwnerType.Name,
    // ordinal) when given. The same AvaloniaProperty instance can legitimately surface once after
    // CollectProperties' dedupe (e.g. via AddOwner) - that is not ambiguity.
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

    // AvaloniaPropertyRegistry.Instance.GetRegistered(AvaloniaObject) and
    // .GetRegisteredAttached(Type) each walk the full base-type chain internally and cache their
    // result (verified fact, both 11.x/12.x - _reference/*/src/Avalonia.Base/
    // AvaloniaPropertyRegistry.cs) - call each exactly once and union + dedupe by reference rather
    // than re-walking base types ourselves.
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
            // A direct property's getter is caller-supplied code from the inspected app and can
            // throw (same risk GetPriority already guards two lines below) - degrade this row
            // rather than aborting the whole getProps read (design §7.1).
            return new ValueDto(
                ValueKind.Complex, null, property.PropertyType.Name, $"<{ex.GetType().Name} in getter>", false);
        }
    }

    private static string GetPriority(AvaloniaObject node, AvaloniaProperty property)
    {
        try
        {
            // AvaloniaObjectExtensions.GetDiagnostic is public on both lines and returns the
            // resolved AvaloniaPropertyValue (Value/Priority/IsOverriddenCurrentValue) - verified
            // fact, _reference/*/src/Avalonia.Base/Diagnostics/AvaloniaObjectExtensions.cs.
            var diagnostic = node.GetDiagnostic(property);
            return diagnostic.Priority == BindingPriority.Unset ? "Unset" : diagnostic.Priority.ToString();
        }
        catch (Exception)
        {
            // An unset/inapplicable property can throw out of GetDiagnostic instead of cleanly
            // reporting BindingPriority.Unset - degrade to "Unset" either way (design §7.1: a
            // read must never fail because one property's diagnostic is unavailable).
            return "Unset";
        }
    }
}
