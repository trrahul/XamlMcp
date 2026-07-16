using System.Collections;
using System.ComponentModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using Avalonia.Styling;
using AvaloniaAiInspector.Protocol;
using AvaloniaAiInspector.Protocol.JsonRpc;

namespace AvaloniaAiInspector.Agent.Values;

/// <summary>§7.1: bounded depth-1 encoding + the set-prop mutation codec.</summary>
public static class ValueCodec
{
    /// <summary>Cap on <see cref="ValueDto.Text"/>; longer text is prefixed and flagged.</summary>
    public const int MaxTextLength = 256;

    // First 3 items of a collection summary; each item's own short text is capped independently
    // (never via Encode - collections never recurse into the full codec, design §7.1).
    private const int CollectionSampleLength = 32;
    private const int CollectionSampleCount = 3;

    /// <summary>Encodes any value as a bounded ValueDto; never throws for exotic values.</summary>
    public static ValueDto Encode(object? value)
        => value switch
        {
            null => new ValueDto(ValueKind.Null, null, null, null, false),
            bool b => Bounded(ValueKind.Boolean, SafeToString(b), typeof(bool).Name, null),
            byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal
                => EncodeNumber(value),
            string s => Bounded(ValueKind.String, s, typeof(string).Name, null),
            Enum e => Bounded(ValueKind.Enum, SafeToString(e), e.GetType().Name, null),
            Color color => Bounded(ValueKind.Color, SafeToString(color), nameof(Color), null),
            IBrush brush => EncodeBrush(brush),
            Avalonia.Thickness thickness
                => Bounded(ValueKind.Thickness, SafeToString(thickness), nameof(Avalonia.Thickness), null),
            Avalonia.Rect rect => Bounded(ValueKind.Rect, SafeToString(rect), nameof(Avalonia.Rect), null),
            Avalonia.Point point => Bounded(ValueKind.Point, SafeToString(point), nameof(Avalonia.Point), null),
            // Fact correction vs. the M4 plan: Avalonia.Data.IBinding was removed entirely on the
            // 12.x line, and Avalonia.Data.BindingBase (the concrete common base of Binding/
            // MultiBinding/CompiledBinding/TemplateBinding/DynamicResourceExtension on both lines)
            // *relocated assemblies* - 11.x declares it in Avalonia.Markup.dll
            // (_reference/Avalonia-11/src/Markup/Avalonia.Markup/Data/BindingBase.cs), 12.x in
            // Avalonia.Base.dll (_reference/Avalonia/src/Avalonia.Base/Data/BindingBase.cs). A
            // compiled reference to either type embeds an assembly-qualified token; loading Agent
            // (built against 11.3.18) against the other line throws TypeLoadException the first
            // time this method JITs, for every value, not just bindings - reproduced locally
            // against the real 12.1.0 package. So this walks the runtime type's base-type names
            // by string instead of pattern-matching a compiled type reference (Tier-S style, but
            // for a relocated Tier-P type rather than a hidden member).
            _ when IsBindingBase(value) => EncodeBinding(value),
            // Avalonia.Styling.ITemplate does not cover the 2-arg ITemplate<TParam,TControl> family
            // (IDataTemplate lives in Avalonia.Controls.Templates and shares no common base) - both
            // branches must be checked (verified fact, both 11.x and 12.x).
            ITemplate or IDataTemplate => EncodeTemplate(value),
            Control control => EncodeControlRef(control),
            IEnumerable enumerable => EncodeCollection(enumerable),
            _ => EncodeComplex(value),
        };

    /// <summary>
    /// Converts the wire text to an instance of <paramref name="targetType"/> for set-prop.
    /// Throws NotSettable for codec-less kinds (binding/template/control-ref/complex);
    /// InvalidQuery when the text cannot convert. <see cref="ValueKind.Unset"/> is the caller's
    /// job (ClearValue) and must never reach this method - that is a programming error, asserted
    /// with InvalidOperationException rather than a wire error.
    /// </summary>
    public static object? ConvertForSet(ValueDto value, Type targetType)
    {
        if (value.Kind is ValueKind.Binding or ValueKind.Template or ValueKind.ControlRef or ValueKind.Complex)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.NotSettable, $"kind '{value.Kind}' has no mutation codec");
        }

        if (value.Kind == ValueKind.Unset)
        {
            throw new InvalidOperationException(
                "ConvertForSet does not handle Unset - the caller must ClearValue before conversion.");
        }

        var underlying = Nullable.GetUnderlyingType(targetType);
        if (underlying is not null)
        {
            if (string.IsNullOrEmpty(value.Text))
            {
                return null;
            }

            targetType = underlying;
        }

        var text = value.Text ?? string.Empty;

        try
        {
            return ConvertText(text, targetType);
        }
        catch (Exception ex) when (ex is not InspectorRpcException)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"cannot convert '{text}' to {targetType.Name}: {ex.Message}");
        }
    }

    private static object? ConvertText(string text, Type targetType)
    {
        if (targetType == typeof(string))
        {
            return text;
        }

        if (targetType.IsEnum)
        {
            return Enum.Parse(targetType, text, ignoreCase: true);
        }

        if (IsNumericPrimitive(targetType))
        {
            return Convert.ChangeType(text, targetType, CultureInfo.InvariantCulture);
        }

        if (targetType == typeof(bool))
        {
            return bool.Parse(text);
        }

        if (targetType == typeof(Color))
        {
            return Color.Parse(text);
        }

        if (targetType == typeof(Avalonia.Thickness))
        {
            return Avalonia.Thickness.Parse(text);
        }

        if (targetType == typeof(Avalonia.Point))
        {
            return Avalonia.Point.Parse(text);
        }

        if (targetType == typeof(Avalonia.CornerRadius))
        {
            return Avalonia.CornerRadius.Parse(text);
        }

        if (targetType == typeof(Avalonia.Rect))
        {
            return Avalonia.Rect.Parse(text);
        }

        if (targetType == typeof(IBrush) || typeof(Brush).IsAssignableFrom(targetType))
        {
            // Brush.Parse returns IBrush - Brush itself is abstract (verified fact, both lines).
            return Brush.Parse(text);
        }

        return TypeDescriptor.GetConverter(targetType).ConvertFromInvariantString(text);
    }

    private static ValueDto EncodeNumber(object value)
        => Bounded(ValueKind.Number, SafeToString(value), value.GetType().Name, null);

    private static ValueDto EncodeBrush(IBrush brush)
    {
        var typeName = brush.GetType().Name;
        var summary = brush is ISolidColorBrush solid
            ? $"{SafeToString(solid.Color)}, opacity {SafeToString(solid.Opacity)}"
            : typeName;
        return Bounded(ValueKind.Brush, null, typeName, summary);
    }

    // Walks the runtime type's base-type chain by full name only - never a compiled reference to
    // Avalonia.Data.BindingBase itself (see the comment on Encode's binding branch: that type's
    // declaring assembly differs between the 11.x and 12.x lines, so a direct reference throws
    // TypeLoadException on whichever line the Agent was not compiled against).
    private static bool IsBindingBase(object value)
    {
        for (var type = value.GetType(); type is not null; type = type.BaseType)
        {
            if (type.FullName == "Avalonia.Data.BindingBase")
            {
                return true;
            }
        }

        return false;
    }

    private static ValueDto EncodeBinding(object value)
    {
        var typeName = value.GetType().Name;
        return Bounded(ValueKind.Binding, null, typeName, typeName);
    }

    private static ValueDto EncodeTemplate(object value)
    {
        var typeName = value.GetType().Name;
        return Bounded(ValueKind.Template, null, typeName, typeName);
    }

    private static ValueDto EncodeControlRef(Control control)
    {
        var typeName = control.GetType().Name;
        var summary = string.IsNullOrEmpty(control.Name) ? typeName : $"{typeName}#{control.Name}";
        return Bounded(ValueKind.ControlRef, null, typeName, summary);
    }

    private static ValueDto EncodeCollection(IEnumerable enumerable)
    {
        var typeName = enumerable.GetType().Name;

        var samples = new List<string>(CollectionSampleCount);
        string? enumerationError = null;
        IEnumerator? enumerator = null;
        try
        {
            enumerator = enumerable.GetEnumerator();
            while (samples.Count < CollectionSampleCount && enumerator.MoveNext())
            {
                samples.Add(ShortText(enumerator.Current));
            }
        }
        catch (Exception ex)
        {
            // A hostile/broken enumerator (GetEnumerator or MoveNext) must degrade to a
            // placeholder summary, not abort the whole read - same contract as SafeToString.
            enumerationError = $"<{ex.GetType().Name} while enumerating>";
        }
        finally
        {
            (enumerator as IDisposable)?.Dispose();
        }

        string body = enumerationError ?? $"first: {string.Join(", ", samples)}";
        var summary = enumerable is ICollection collection ? $"count: {collection.Count}; {body}" : body;

        return Bounded(ValueKind.Collection, null, typeName, summary);
    }

    private static ValueDto EncodeComplex(object value)
    {
        var typeName = value.GetType().Name;
        return Bounded(ValueKind.Complex, SafeToString(value), typeName, typeName);
    }

    // Each item's short text: invariant ToString, truncated to 32 chars - never a recursive
    // Encode() call (design §7.1 depth-1 rule).
    private static string ShortText(object? item)
    {
        if (item is null)
        {
            return "null";
        }

        var text = SafeToString(item);

        return text.Length <= CollectionSampleLength ? text : text[..CollectionSampleLength];
    }

    // Values passed through this codec come from the inspected app, not this process - a
    // throwing ToString()/IFormattable.ToString() (or one that returns null) must degrade to a
    // placeholder naming the exception type rather than aborting the whole read. Precedent:
    // StyleDiagnosticsCompat.SafeValueText.
    private static string SafeToString(object value)
    {
        try
        {
            var text = value is IFormattable formattable
                ? formattable.ToString(null, CultureInfo.InvariantCulture)
                : value.ToString();
            return text ?? string.Empty;
        }
        catch (Exception ex)
        {
            return $"<{ex.GetType().Name} in ToString()>";
        }
    }

    private static ValueDto Bounded(ValueKind kind, string? text, string? typeName, string? summary)
    {
        if (text is null || text.Length <= MaxTextLength)
        {
            return new ValueDto(kind, text, typeName, summary, false);
        }

        return new ValueDto(kind, text[..MaxTextLength], typeName, summary, true);
    }

    private static bool IsNumericPrimitive(Type type)
        => type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
            || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong)
            || type == typeof(float) || type == typeof(double) || type == typeof(decimal);
}
