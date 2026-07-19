using System.Reflection;
using Microsoft.Maui.Controls;

namespace XamlMcp.Maui.Values;

internal sealed record MauiPropertyEntry(BindableProperty Property);

internal static class MauiPropertyCatalog
{
    public static IReadOnlyList<MauiPropertyEntry> Collect(BindableObject node)
    {
        var properties = new List<MauiPropertyEntry>();
        var seen = new HashSet<BindableProperty>(ReferenceEqualityComparer.Instance);
        for (var type = node.GetType(); type is not null; type = type.BaseType)
        {
            foreach (var field in type.GetFields(
                         BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (!typeof(BindableProperty).IsAssignableFrom(field.FieldType))
                {
                    continue;
                }
                BindableProperty? property;
                try
                {
                    property = field.GetValue(null) as BindableProperty;
                }
                catch (Exception)
                {
                    continue;
                }
                if (property is not null && seen.Add(property))
                {
                    properties.Add(new MauiPropertyEntry(property));
                }
            }
        }

        return properties
            .OrderBy(entry => entry.Property.DeclaringType.Name, StringComparer.Ordinal)
            .ThenBy(entry => entry.Property.PropertyName, StringComparer.Ordinal)
            .ToArray();
    }
}
