using System.Reflection;
using Avalonia;
using Avalonia.Data;

namespace XamlMcp.Avalonia.Compat;

/// <summary>A stable, reflection-free view of one Avalonia binding expression.</summary>
public sealed record AvaloniaBindingInfo(
    string Kind,
    string TargetProperty,
    string? Path,
    string? FrameworkDescription,
    object? Source,
    string? SourceType,
    string? ConverterType,
    object? CurrentValue,
    bool CurrentValueIsUnset,
    bool IsRunning,
    string Priority,
    string ErrorType,
    string LeafSourceState,
    bool LeafValueIsUnset,
    IReadOnlyList<string> UnavailableFields);

/// <summary>Normalizes Avalonia's public-at-runtime binding members behind one compatibility probe.</summary>
public static class BindingDiagnosticsCompat
{
    /// <summary>Probes and constructs the normalized binding reader.</summary>
    public static CompatMember<Func<BindingExpressionBase, AvaloniaBindingInfo>> ResolveGetBindingInfo()
        => CompatMember<Func<BindingExpressionBase, AvaloniaBindingInfo>>.Probe("bindingDiagnostics", () =>
        {
            var contract = typeof(BindingExpressionBase).Assembly.GetType(
                    "Avalonia.Data.Core.UntypedBindingExpressionBase")
                ?? throw new MissingMemberException("UntypedBindingExpressionBase runtime contract not found.");
            var description = RequireProperty(contract, "Description");
            var errorType = RequireProperty(contract, "ErrorType");
            var isRunning = RequireProperty(contract, "IsRunning");
            var priority = RequireProperty(contract, "Priority");
            var targetProperty = RequireProperty(contract, "TargetProperty");
            var getValue = contract.GetMethod("GetValue", Type.EmptyTypes)
                ?? throw new MissingMemberException($"{contract.FullName}.GetValue not found.");

            return expression =>
            {
                var unavailable = new List<string>();
                var runtimeType = expression.GetType();
                var frameworkDescription = SafeGet(description, expression)?.ToString();
                var leaf = ReadOptional(
                    runtimeType.GetProperty("LeafNode"), expression, "bindings.source", unavailable);
                var source = ReadOptional(
                    leaf?.GetType().GetProperty("Source"), leaf, "bindings.source", unavailable);
                var leafValue = ReadOptional(
                    leaf?.GetType().GetProperty("Value"), leaf, "bindings.path", unavailable);
                var currentValue = SafeInvoke(getValue, expression, out var currentValueAvailable);
                if (!currentValueAvailable) unavailable.Add("bindings.currentValue");
                var converter = ReadOptional(
                    runtimeType.GetProperty("Converter"), expression, "bindings.converter", unavailable);
                var reportedSourceType = ReadOptional(
                    runtimeType.GetProperty("SourceType"), expression, "bindings.sourceType", unavailable) as Type;
                if (source is not null)
                {
                    unavailable.Remove("bindings.sourceType");
                }
                if (frameworkDescription is null)
                {
                    unavailable.Add("bindings.path");
                }

                return new AvaloniaBindingInfo(
                    runtimeType.Name,
                    (SafeGet(targetProperty, expression) as AvaloniaProperty)?.Name ?? "?",
                    PathFromDescription(frameworkDescription),
                    frameworkDescription,
                    source,
                    source?.GetType().FullName ?? reportedSourceType?.FullName,
                    converter?.GetType().FullName,
                    currentValue,
                    ReferenceEquals(currentValue, AvaloniaProperty.UnsetValue),
                    SafeGet(isRunning, expression) as bool? ?? false,
                    SafeGet(priority, expression)?.ToString() ?? "Unknown",
                    SafeGet(errorType, expression)?.ToString() ?? "Unknown",
                    leaf is null ? "unavailable" : source is null ? "null" : "present",
                    leaf is not null && ReferenceEquals(leafValue, AvaloniaProperty.UnsetValue),
                    unavailable.Distinct(StringComparer.Ordinal).ToArray());
            };
        });

    private static string? PathFromDescription(string? description)
        => string.IsNullOrWhiteSpace(description) ? null : description;

    private static PropertyInfo RequireProperty(Type type, string name)
        => type.GetProperty(name)
            ?? throw new MissingMemberException($"{type.FullName}.{name} not found.");

    private static object? SafeGet(PropertyInfo? property, object? instance)
    {
        if (property is null || instance is null)
        {
            return null;
        }

        try
        {
            return property.GetValue(instance);
        }
        catch
        {
            return null;
        }
    }

    private static object? ReadOptional(
        PropertyInfo? property,
        object? instance,
        string field,
        ICollection<string> unavailable)
    {
        if (property is null || instance is null)
        {
            unavailable.Add(field);
            return null;
        }

        try
        {
            return property.GetValue(instance);
        }
        catch
        {
            unavailable.Add(field);
            return null;
        }
    }

    private static object? SafeInvoke(MethodInfo method, object instance, out bool available)
    {
        try
        {
            available = true;
            return method.Invoke(instance, null);
        }
        catch
        {
            available = false;
            return AvaloniaProperty.UnsetValue;
        }
    }
}
