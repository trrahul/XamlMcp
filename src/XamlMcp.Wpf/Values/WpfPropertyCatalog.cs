using System.ComponentModel;
using System.Windows;

namespace XamlMcp.Wpf.Values;

/// <summary>One dependency property and its stable owner/name wire identity.</summary>
public sealed record WpfPropertyEntry(DependencyProperty Property, Type OwnerType);

/// <summary>Discovers descriptor-visible and locally attached WPF dependency properties.</summary>
public static class WpfPropertyCatalog
{
    /// <summary>Collects dependency properties, deduped by owner short name and property name.</summary>
    public static IReadOnlyList<WpfPropertyEntry> Collect(DependencyObject node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var entries = new Dictionary<(string Owner, string Name), WpfPropertyEntry>();
        foreach (PropertyDescriptor descriptor in TypeDescriptor.GetProperties(node))
        {
            try
            {
                if (DependencyPropertyDescriptor.FromProperty(descriptor) is { } dependencyDescriptor)
                {
                    Add(entries, dependencyDescriptor.DependencyProperty);
                }
            }
            catch (Exception)
            {
                // A third-party descriptor must not abort the complete property list.
            }
        }

        var locals = node.GetLocalValueEnumerator();
        while (locals.MoveNext())
        {
            Add(entries, locals.Current.Property);
        }

        return entries.Values
            .OrderBy(entry => entry.OwnerType.Name, StringComparer.Ordinal)
            .ThenBy(entry => entry.Property.Name, StringComparer.Ordinal)
            .ToArray();
    }

    private static void Add(
        IDictionary<(string Owner, string Name), WpfPropertyEntry> entries,
        DependencyProperty property)
    {
        var key = (property.OwnerType.Name, property.Name);
        entries.TryAdd(key, new WpfPropertyEntry(property, property.OwnerType));
    }
}
