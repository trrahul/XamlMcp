using Avalonia;

namespace XamlMcp.Avalonia.Values;

/// <summary>The node's registered + attached AvaloniaProperties, deduped; shared by props and command-slot discovery.</summary>
internal static class AvaloniaPropertyCollection
{
    // GetRegistered/GetRegisteredAttached each already walk the full base-type chain and cache
    // their result - call each exactly once and union + dedupe by reference rather than
    // re-walking base types ourselves.
    public static List<AvaloniaProperty> CollectAll(AvaloniaObject node)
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
}
