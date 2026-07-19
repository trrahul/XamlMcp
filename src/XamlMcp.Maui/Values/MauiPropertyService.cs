using Microsoft.Maui.Controls;
using XamlMcp.Maui.Nodes;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Maui.Values;

/// <summary>Public bindable-property enumeration and mutation.</summary>
public sealed class MauiPropertyService(MauiNodeRegistry nodes)
{
    /// <summary>Returns the public bindable-property catalog and effective values.</summary>
    public PropsResult GetProps(PropsRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var node = ResolveBindable(request.Ref);
        var rows = MauiPropertyCatalog.Collect(node)
            .Where(entry => string.IsNullOrEmpty(request.Filter)
                || entry.Property.PropertyName.Contains(
                    request.Filter,
                    StringComparison.OrdinalIgnoreCase))
            .Select(entry => Row(node, entry.Property))
            .ToArray();
        var slots = MauiCommandSlots.Discover(node)
            .Where(slot => MauiCommandSlots.SafeGet(slot.Command, node) is not null)
            .ToArray();
        return new PropsResult(
            rows,
            slots.Length == 0 ? [] : ["command"],
            slots.Select(slot => MauiCommandSlots.Describe(node, slot)).ToArray());
    }

    /// <summary>Writes or clears one unambiguous public bindable property.</summary>
    public SetPropResult SetProp(SetPropRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var node = ResolveBindable(request.Ref);
        var property = Resolve(node, request.Owner, request.Name);
        if (property.IsReadOnly)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.NotSettable,
                $"property '{property.PropertyName}' is read-only");
        }

        try
        {
            if (request.Value.Kind == ValueKind.Unset)
            {
                node.ClearValue(property);
            }
            else
            {
                node.SetValue(property, MauiValueCodec.ConvertForSet(request.Value, property.ReturnType));
            }
        }
        catch (InspectorRpcException)
        {
            throw;
        }
        catch (Exception)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"MAUI rejected the value for '{property.PropertyName}'");
        }

        return new SetPropResult(SafeValue(node, property), Priority(node, property));
    }

    private BindableObject ResolveBindable(NodeRef reference)
        => nodes.Resolve(reference) is BindableObject bindable
            ? bindable
            : throw new InspectorRpcException(
                InspectorErrorCode.UnsupportedCapability,
                "The MAUI logical node does not expose bindable properties.");

    private static BindableProperty Resolve(BindableObject node, string? owner, string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                "property name is required");
        }

        var candidates = MauiPropertyCatalog.Collect(node)
            .Select(entry => entry.Property)
            .Where(property => string.Equals(
                property.PropertyName,
                name,
                StringComparison.Ordinal))
            .Where(property => owner is null || string.Equals(
                property.DeclaringType.Name,
                owner,
                StringComparison.Ordinal))
            .ToArray();
        if (candidates.Length == 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"no property '{name}' on {node.GetType().Name}");
        }
        if (candidates.Length > 1)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"property '{name}' is ambiguous - specify owner: "
                + string.Join(", ", candidates
                    .Select(property => property.DeclaringType.Name)
                    .OrderBy(value => value, StringComparer.Ordinal)));
        }
        return candidates[0];
    }

    private static PropertyInfoDto Row(BindableObject node, BindableProperty property)
        => new(
            property.DeclaringType.Name,
            property.PropertyName,
            property.ReturnType.Name,
            SafeValue(node, property),
            Priority(node, property),
            property.IsReadOnly);

    private static ValueDto SafeValue(BindableObject node, BindableProperty property)
    {
        try
        {
            return MauiValueCodec.Encode(node.GetValue(property));
        }
        catch (Exception exception)
        {
            return new ValueDto(
                ValueKind.Complex,
                null,
                property.ReturnType.Name,
                $"<{exception.GetType().Name} while reading>",
                false);
        }
    }

    private static string Priority(BindableObject node, BindableProperty property)
        => node.IsSet(property) ? "Local" : "Default";
}
