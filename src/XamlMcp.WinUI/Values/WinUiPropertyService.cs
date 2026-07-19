using Microsoft.UI.Xaml;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Interaction;
using XamlMcp.WinUI.Nodes;

namespace XamlMcp.WinUI.Values;

/// <summary>Known public dependency-property reads and mutations for current WinUI nodes.</summary>
public sealed class WinUiPropertyService(WinUiNodeRegistry nodes)
{
    /// <summary>Returns known public properties with local/non-local source fidelity.</summary>
    public PropsResult GetProps(PropsRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var node = nodes.Resolve(request.Ref);
        var rows = WinUiPropertyCatalog.Collect(node)
            .Where(entry => string.IsNullOrEmpty(request.Filter)
                || entry.Name.Contains(request.Filter, StringComparison.OrdinalIgnoreCase))
            .Select(entry => Row(node, entry))
            .ToArray();
        var slots = WinUiCommandSlots.Discover(node);
        var commandSlots = slots.Select(slot => WinUiCommandSlots.Describe(node, slot)).ToArray();
        var patterns = node is FrameworkElement element
            ? WinUiActionPatterns.Discover(element, slots.Count != 0)
            : [];
        return new PropsResult(rows, patterns, commandSlots);
    }

    /// <summary>Writes or clears one unambiguous known public dependency property.</summary>
    public SetPropResult SetProp(SetPropRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var node = nodes.Resolve(request.Ref);
        var entry = Resolve(node, request.Owner, request.Name);
        if (entry.IsReadOnly)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.NotSettable,
                $"property '{entry.Name}' is read-only");
        }

        try
        {
            if (request.Value.Kind == ValueKind.Unset)
            {
                node.ClearValue(entry.Property);
            }
            else
            {
                node.SetValue(entry.Property, WinUiValueCodec.ConvertForSet(request.Value, entry.PropertyType));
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
                $"WinUI rejected the value for '{entry.Name}'");
        }

        return new SetPropResult(SafeValue(node, entry), Priority(node, entry.Property));
    }

    private static WinUiPropertyEntry Resolve(DependencyObject node, string? owner, string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            throw new InspectorRpcException(InspectorErrorCode.InvalidQuery, "property name is required");
        }
        var candidates = WinUiPropertyCatalog.Collect(node)
            .Where(entry => string.Equals(entry.Name, name, StringComparison.Ordinal))
            .Where(entry => owner is null || string.Equals(entry.OwnerType.Name, owner, StringComparison.Ordinal))
            .ToArray();
        if (candidates.Length == 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"no known public property '{name}' on {node.GetType().Name}");
        }
        if (candidates.Length > 1)
        {
            var owners = candidates.Select(candidate => candidate.OwnerType.Name).Order(StringComparer.Ordinal);
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"property '{name}' is ambiguous - specify owner: {string.Join(", ", owners)}");
        }
        return candidates[0];
    }

    private static PropertyInfoDto Row(DependencyObject node, WinUiPropertyEntry entry)
        => new(
            entry.OwnerType.Name,
            entry.Name,
            entry.PropertyType.Name,
            SafeValue(node, entry),
            Priority(node, entry.Property),
            entry.IsReadOnly);

    private static ValueDto SafeValue(DependencyObject node, WinUiPropertyEntry entry)
    {
        try { return WinUiValueCodec.Encode(node.GetValue(entry.Property)); }
        catch (Exception exception)
        {
            return new ValueDto(
                ValueKind.Complex,
                null,
                entry.PropertyType.Name,
                $"<{exception.GetType().Name} while reading>",
                false);
        }
    }

    private static string Priority(DependencyObject node, DependencyProperty property)
    {
        try
        {
            return ReferenceEquals(node.ReadLocalValue(property), DependencyProperty.UnsetValue)
                ? "non-local"
                : "local";
        }
        catch (Exception)
        {
            return "unknown";
        }
    }
}
