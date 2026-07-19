using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace XamlMcp.WinUI.Values;

/// <summary>One public WinUI dependency property and its stable wire identity.</summary>
public sealed record WinUiPropertyEntry(
    DependencyProperty Property,
    Type OwnerType,
    string Name,
    Type PropertyType,
    bool IsReadOnly);

/// <summary>Discovers public dependency properties from a bounded known owner catalog.</summary>
public static class WinUiPropertyCatalog
{
    private static readonly Type[] s_attachedOwners =
    [
        typeof(Grid),
        typeof(Canvas),
        typeof(ScrollViewer),
        typeof(ToolTipService),
    ];

    /// <summary>Collects type-hierarchy and known attached dependency properties.</summary>
    public static IReadOnlyList<WinUiPropertyEntry> Collect(DependencyObject node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var entries = new Dictionary<(string Owner, string Name), WinUiPropertyEntry>();
        for (var current = node.GetType(); current is not null; current = current.BaseType)
        {
            AddDeclared(entries, current);
        }
        foreach (var owner in s_attachedOwners)
        {
            AddDeclared(entries, owner);
        }
        return entries.Values
            .OrderBy(entry => entry.OwnerType.Name, StringComparer.Ordinal)
            .ThenBy(entry => entry.Name, StringComparer.Ordinal)
            .ToArray();
    }

    private static void AddDeclared(
        IDictionary<(string Owner, string Name), WinUiPropertyEntry> entries,
        Type owner)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly;
        foreach (var member in owner.GetMembers(flags))
        {
            DependencyProperty? property = member switch
            {
                PropertyInfo { PropertyType: { } type } propertyInfo
                    when type == typeof(DependencyProperty) && propertyInfo.GetIndexParameters().Length == 0
                    => SafeGet(() => propertyInfo.GetValue(null)),
                FieldInfo { FieldType: { } type } fieldInfo when type == typeof(DependencyProperty)
                    => SafeGet(() => fieldInfo.GetValue(null)),
                _ => null,
            };
            if (property is null || !member.Name.EndsWith("Property", StringComparison.Ordinal))
            {
                continue;
            }

            var name = member.Name[..^"Property".Length];
            var instanceProperty = owner
                .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .FirstOrDefault(property => property.Name == name
                    && property.GetIndexParameters().Length == 0);
            var attachedGetter = owner.GetMethod(
                $"Get{name}", BindingFlags.Public | BindingFlags.Static, [typeof(DependencyObject)]);
            var attachedSetter = owner.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(method => method.Name == $"Set{name}" && method.GetParameters().Length == 2);
            var propertyType = instanceProperty?.PropertyType
                ?? attachedGetter?.ReturnType
                ?? attachedSetter?.GetParameters()[1].ParameterType
                ?? typeof(object);
            var readOnly = instanceProperty is not null
                ? instanceProperty.SetMethod is null
                : attachedGetter is not null && attachedSetter is null;
            entries.TryAdd(
                (owner.Name, name),
                new WinUiPropertyEntry(property, owner, name, propertyType, readOnly));
        }
    }

    private static DependencyProperty? SafeGet(Func<object?> getter)
    {
        try { return getter() as DependencyProperty; }
        catch (Exception) { return null; }
    }
}
