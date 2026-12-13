using System.Reflection;
using Avalonia.Data;

namespace XamlMcp.Avalonia.Compat;

/// <summary>Reads retained native MultiBinding inputs and converter without evaluating them.</summary>
internal static class BindingCompositeCompat
{
    internal static CompatMember<Func<BindingExpressionBase, IReadOnlyList<BindingExpressionBase?>>> ResolveGetChildren()
        => CompatMember<Func<BindingExpressionBase, IReadOnlyList<BindingExpressionBase?>>>.Probe(
            "multiBindingChildren", () =>
            {
                var (type, property) = ResolveProperty("Expressions", propertyType =>
                    propertyType.IsSZArray &&
                    propertyType.GetElementType() == typeof(BindingExpressionBase).Assembly.GetType(
                        "Avalonia.Data.Core.UntypedBindingExpressionBase"));

                return expression =>
                {
                    RequireExactType(expression, type);
                    // This is the runtime's retained array, not an arbitrary application enumerable.
                    // Its null slots preserve unstarted/stopped input positions for the projection.
                    return property.GetValue(expression) as BindingExpressionBase?[]
                        ?? throw new InvalidOperationException("MultiBinding child expressions are unavailable.");
                };
            });

    internal static CompatMember<Func<BindingExpressionBase, object?>> ResolveGetConverter()
        => CompatMember<Func<BindingExpressionBase, object?>>.Probe("multiBindingConverter", () =>
        {
            var (type, property) = ResolveProperty("Converter", propertyType =>
                propertyType.IsInterface &&
                propertyType.FullName == "Avalonia.Data.Converters.IMultiValueConverter");

            return expression =>
            {
                RequireExactType(expression, type);
                return property.GetValue(expression);
            };
        });

    private static (Type Type, PropertyInfo Property) ResolveProperty(
        string name,
        Func<Type, bool> acceptsType)
    {
        // Both 11.3.18 and 12.1.0 retain these members on the native expression itself.
        // Probe each optional contract separately; a change disables only that field.
        var type = typeof(BindingExpressionBase).Assembly.GetType("Avalonia.Data.Core.MultiBindingExpression");
        var property = type?.GetProperty(name,
            BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        if (type is null || !typeof(BindingExpressionBase).IsAssignableFrom(type) ||
            property?.GetMethod is not { IsStatic: false } ||
            property.GetIndexParameters().Length != 0 || !acceptsType(property.PropertyType))
        {
            throw new MissingMemberException($"MultiBindingExpression.{name} runtime contract changed.");
        }

        return (type, property);
    }

    private static void RequireExactType(BindingExpressionBase expression, Type type)
    {
        if (expression.GetType() != type)
        {
            throw new NotSupportedException("The binding is not the native MultiBinding expression.");
        }
    }
}
