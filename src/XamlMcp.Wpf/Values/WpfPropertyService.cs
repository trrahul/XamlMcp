using System.Windows;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Interaction;
using XamlMcp.Wpf.Nodes;

namespace XamlMcp.Wpf.Values;

/// <summary>Dependency-property enumeration and mutation for current WPF snapshot nodes.</summary>
public sealed class WpfPropertyService(WpfNodeRegistry nodes)
{
    /// <summary>Returns dependency properties and normalized effective value sources.</summary>
    public PropsResult GetProps(PropsRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var node = nodes.Resolve(request.Ref);
        var rows = WpfPropertyCatalog.Collect(node)
            .Where(entry => string.IsNullOrEmpty(request.Filter)
                || entry.Property.Name.Contains(request.Filter, StringComparison.OrdinalIgnoreCase))
            .Select(entry => Row(node, entry))
            .ToArray();
        var discoveredSlots = WpfCommandSlots.Discover(node);
        var commandSlots = discoveredSlots
            .Select(slot => WpfCommandSlots.Describe(node, slot))
            .ToArray();
        var patterns = node is UIElement element
            ? WpfActionPatterns.Discover(element, discoveredSlots.Count != 0)
            : [];
        return new PropsResult(rows, patterns, commandSlots);
    }

    /// <summary>Writes or clears one unambiguous dependency property.</summary>
    public SetPropResult SetProp(SetPropRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var node = nodes.Resolve(request.Ref);
        var entry = Resolve(node, request.Owner, request.Name);
        if (entry.Property.ReadOnly)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.NotSettable,
                $"property '{entry.Property.Name}' is read-only");
        }

        try
        {
            if (request.Value.Kind == ValueKind.Unset)
            {
                node.ClearValue(entry.Property);
            }
            else
            {
                var converted = WpfValueCodec.ConvertForSet(
                    request.Value,
                    entry.Property.PropertyType);
                node.SetValue(entry.Property, converted);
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
                $"WPF rejected the value for '{entry.Property.Name}'");
        }

        return new SetPropResult(
            SafeValue(node, entry.Property),
            Priority(node, entry.Property));
    }

    private static WpfPropertyEntry Resolve(DependencyObject node, string? owner, string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                "property name is required");
        }
        var candidates = WpfPropertyCatalog.Collect(node)
            .Where(entry => string.Equals(entry.Property.Name, name, StringComparison.Ordinal))
            .Where(entry => owner is null
                || string.Equals(entry.OwnerType.Name, owner, StringComparison.Ordinal))
            .ToArray();
        if (candidates.Length == 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"no property '{name}' on {node.GetType().Name}");
        }
        if (candidates.Length > 1)
        {
            var owners = candidates
                .Select(candidate => candidate.OwnerType.Name)
                .OrderBy(candidate => candidate, StringComparer.Ordinal);
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"property '{name}' is ambiguous - specify owner: {string.Join(", ", owners)}");
        }
        return candidates[0];
    }

    private static PropertyInfoDto Row(DependencyObject node, WpfPropertyEntry entry)
        => new(
            entry.OwnerType.Name,
            entry.Property.Name,
            entry.Property.PropertyType.Name,
            SafeValue(node, entry.Property),
            Priority(node, entry.Property),
            entry.Property.ReadOnly);

    private static ValueDto SafeValue(DependencyObject node, DependencyProperty property)
    {
        try
        {
            return WpfValueCodec.Encode(node.GetValue(property));
        }
        catch (Exception exception)
        {
            return new ValueDto(
                ValueKind.Complex,
                null,
                property.PropertyType.Name,
                $"<{exception.GetType().Name} while reading>",
                false);
        }
    }

    private static string Priority(DependencyObject node, DependencyProperty property)
    {
        try
        {
            return DependencyPropertyHelper.GetValueSource(node, property).BaseValueSource switch
            {
                BaseValueSource.Default => "Default",
                BaseValueSource.Inherited => "Inherited",
                BaseValueSource.Style => "Style",
                BaseValueSource.StyleTrigger => "StyleTrigger",
                BaseValueSource.Local => "Local",
                var source => source.ToString(),
            };
        }
        catch (Exception)
        {
            return "Unknown";
        }
    }
}
