using Avalonia;
using Avalonia.Data;
using Avalonia.Diagnostics;
using AvaloniaAiInspector.Agent.Nodes;
using AvaloniaAiInspector.Protocol;
using AvaloniaAiInspector.Protocol.JsonRpc;

namespace AvaloniaAiInspector.Agent.Values;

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

        return new PropsResult(rows);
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
