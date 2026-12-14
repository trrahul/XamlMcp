using System.Reflection;
using Avalonia.Data;

namespace XamlMcp.Avalonia.Compat;

/// <summary>Reads effective modes from known runtime expression contracts without evaluating bindings.</summary>
internal static class BindingModeCompat
{
    public static Func<BindingExpressionBase, string?> CreateReader()
        => CreateReader(typeof(BindingExpressionBase).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    internal static Func<BindingExpressionBase, string?> CreateReader(string? runtimeVersion)
    {
        var assembly = typeof(BindingExpressionBase).Assembly;
        var readers = new Dictionary<Type, Func<BindingExpressionBase, BindingMode?>>();

        // 11.3/12.x: ordinary reflection and compiled bindings keep the mode resolved from
        // target-property metadata in BindingExpression._mode. The public Binding.Mode can
        // still be Default, or can be changed after attachment, so it is not the effective mode.
        AddFieldReader("Avalonia.Data.Core.BindingExpression", defaultMode: null);
        AddFieldReader("Avalonia.Data.Core.IndexerBindingExpression", BindingMode.OneWay);

        // 11.3.18/12.1.0: MultiBindingExpression does not retain the declaration's Mode.
        // It continuously republishes child values and never writes back, including when
        // the declaration requests OneTime. Keep this behavioral inference version-bound:
        // future runtimes may start honoring Mode without retaining the same private shape.
        var multiType = assembly.GetType("Avalonia.Data.Core.MultiBindingExpression");
        var version = runtimeVersion?.Split('+')[0];
        if (version is "11.3.18" or "12.1.0"
            && multiType is not null && typeof(BindingExpressionBase).IsAssignableFrom(multiType))
        {
            readers[multiType] = _ => BindingMode.OneWay;
        }

        // 11.x: TemplateBinding is the expression and exposes Mode publicly. 12.x: the
        // expression is a separate TemplateBindingExpression with a private _mode field.
        // Both template implementations treat Default as OneWay, even for a TwoWay property.
        AddFieldReader("Avalonia.Data.TemplateBindingExpression", BindingMode.OneWay);
        var templateType = assembly.GetType("Avalonia.Data.TemplateBinding");
        var templateMode = templateType?.GetProperty("Mode", BindingFlags.Public | BindingFlags.Instance);
        if (templateType is not null && typeof(BindingExpressionBase).IsAssignableFrom(templateType)
            && templateMode?.PropertyType == typeof(BindingMode)
            && templateMode.GetMethod is not null && templateMode.GetIndexParameters().Length == 0)
        {
            readers[templateType] = expression => ResolveDefault(
                templateMode.GetValue(expression) as BindingMode?, BindingMode.OneWay);
        }

        return expression =>
        {
            // Exact types avoid interpreting similarly named fields on custom expressions.
            if (!readers.TryGetValue(expression.GetType(), out var read))
            {
                return null;
            }

            try
            {
                return read(expression) switch
                {
                    BindingMode.OneWay => nameof(BindingMode.OneWay),
                    BindingMode.TwoWay => nameof(BindingMode.TwoWay),
                    BindingMode.OneTime => nameof(BindingMode.OneTime),
                    BindingMode.OneWayToSource => nameof(BindingMode.OneWayToSource),
                    _ => null,
                };
            }
            catch
            {
                // A missing/trimmed/inaccessible optional member degrades this field only.
                return null;
            }
        };

        void AddFieldReader(string typeName, BindingMode? defaultMode)
        {
            var type = assembly.GetType(typeName);
            var field = type?.GetField("_mode",
                BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (type is not null && typeof(BindingExpressionBase).IsAssignableFrom(type)
                && field?.FieldType == typeof(BindingMode))
            {
                readers[type] = expression => ResolveDefault(field.GetValue(expression) as BindingMode?, defaultMode);
            }
        }
    }

    private static BindingMode? ResolveDefault(BindingMode? mode, BindingMode? defaultMode)
        => mode == BindingMode.Default ? defaultMode : mode;
}
