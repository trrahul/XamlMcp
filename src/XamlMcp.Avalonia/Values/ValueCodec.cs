using System.Collections;
using System.ComponentModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using Avalonia.Styling;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Values;

/// <summary>Bounded depth-1 encoding, plus the set-prop mutation codec.</summary>
public static class ValueCodec
{
    /// <summary>Cap on <see cref="ValueDto.Text"/>; longer text is prefixed and flagged.</summary>
    public const int MaxTextLength = ProtocolValueRules.MaxTextLength;

    // First 3 items of a collection summary; each item's own short text is capped independently
    // (never via Encode - collections never recurse into the full codec).
    private const int CollectionSampleLength = 32;
    private const int CollectionSampleCount = 3;

    /// <summary>Encodes any value as a bounded ValueDto; never throws for exotic values.</summary>
    public static ValueDto Encode(object? value)
        => Encode(value, allowObjectFormatting: true);

    // Composite bindings may expose a live source as an input or pass it through as the result.
    // Even a generated record ToString() can reread a bound getter, including in collection samples.
    internal static ValueDto Encode(object? value, bool allowObjectFormatting)
        => value switch
        {
            null => new ValueDto(ValueKind.Null, null, null, null, false),
            bool b => ProtocolValueRules.Bounded(ValueKind.Boolean, ProtocolValueRules.SafeText(b), typeof(bool).Name, null),
            _ when ProtocolValueRules.IsNumericPrimitive(value.GetType()) => EncodeNumber(value),
            string s => ProtocolValueRules.Bounded(ValueKind.String, s, typeof(string).Name, null),
            Enum e => ProtocolValueRules.Bounded(ValueKind.Enum, ProtocolValueRules.SafeText(e), e.GetType().Name, null),
            Color color => ProtocolValueRules.Bounded(ValueKind.Color, ProtocolValueRules.SafeText(color), nameof(Color), null),
            IBrush brush => allowObjectFormatting ? EncodeBrush(brush) : TypeOnly(ValueKind.Brush, brush),
            global::Avalonia.Thickness thickness
                => ProtocolValueRules.Bounded(ValueKind.Thickness, ProtocolValueRules.SafeText(thickness), nameof(global::Avalonia.Thickness), null),
            global::Avalonia.Rect rect => ProtocolValueRules.Bounded(ValueKind.Rect, ProtocolValueRules.SafeText(rect), nameof(global::Avalonia.Rect), null),
            global::Avalonia.Point point => ProtocolValueRules.Bounded(ValueKind.Point, ProtocolValueRules.SafeText(point), nameof(global::Avalonia.Point), null),
            // Avalonia.Data.BindingBase's declaring assembly differs by line (11.x: Avalonia.Markup.dll,
            // 12.x: Avalonia.Base.dll); a compiled type reference throws TypeLoadException on the other line.
            _ when IsBindingBase(value) => EncodeBinding(value),
            // Avalonia.Styling.ITemplate doesn't cover ITemplate<TParam,TControl> (IDataTemplate has
            // no common base with it), so both branches must be checked.
            ITemplate or IDataTemplate => EncodeTemplate(value),
            Control control => allowObjectFormatting ? EncodeControlRef(control) : TypeOnly(ValueKind.ControlRef, control),
            IEnumerable enumerable => allowObjectFormatting ? EncodeCollection(enumerable) : TypeOnly(ValueKind.Collection, enumerable),
            _ when allowObjectFormatting || value is char or Guid or DateTime or DateTimeOffset or DateOnly or TimeOnly or TimeSpan
                || ReferenceEquals(value, global::Avalonia.AvaloniaProperty.UnsetValue) => EncodeComplex(value),
            _ => TypeOnly(ValueKind.Complex, value),
        };

    private static ValueDto TypeOnly(ValueKind kind, object value)
    {
        var typeName = value.GetType().Name;
        return ProtocolValueRules.Bounded(kind, null, typeName, typeName);
    }

    /// <summary>Converts the wire value to targetType for set-prop; throws NotSettable or InvalidQuery on failure.</summary>
    public static object? ConvertForSet(ValueDto value, Type targetType)
        => ProtocolValueRules.ConvertForSet(value, targetType, ConvertFrameworkText);

    private static object? ConvertFrameworkText(string text, Type targetType)
    {
        if (targetType == typeof(Color))
        {
            return Color.Parse(text);
        }

        if (targetType == typeof(global::Avalonia.Thickness))
        {
            return global::Avalonia.Thickness.Parse(text);
        }

        if (targetType == typeof(global::Avalonia.Point))
        {
            return global::Avalonia.Point.Parse(text);
        }

        if (targetType == typeof(global::Avalonia.CornerRadius))
        {
            return global::Avalonia.CornerRadius.Parse(text);
        }

        if (targetType == typeof(global::Avalonia.Rect))
        {
            return global::Avalonia.Rect.Parse(text);
        }

        if (targetType == typeof(IBrush) || typeof(Brush).IsAssignableFrom(targetType))
        {
            // Brush.Parse returns IBrush - Brush itself is abstract.
            return Brush.Parse(text);
        }

        var converter = TypeDescriptor.GetConverter(targetType);
        if (!converter.CanConvertFrom(typeof(string)))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.NotSettable,
                $"{targetType.Name} has no public invariant string converter");
        }

        return converter.ConvertFromInvariantString(text);
    }

    private static ValueDto EncodeNumber(object value)
        => ProtocolValueRules.Bounded(
            ValueKind.Number, ProtocolValueRules.SafeText(value), value.GetType().Name, null);

    private static ValueDto EncodeBrush(IBrush brush)
    {
        var typeName = brush.GetType().Name;

        if (brush is ISolidColorBrush solid)
        {
            var summary = $"{ProtocolValueRules.SafeText(solid.Color)}, opacity {ProtocolValueRules.SafeText(solid.Opacity)}";
            // Text must round-trip through ConvertForSet/Brush.Parse; explicit #AARRGGBB hex avoids
            // Color.ToString() returning a known-color name instead of hex for exact matches.
            var text = $"#{solid.Color.ToUInt32():x8}";
            return ProtocolValueRules.Bounded(ValueKind.Brush, text, typeName, summary);
        }

        // Non-solid brushes have no text form to round-trip; ConvertForSet's empty-Text guard turns
        // a re-submit into InvalidQuery instead of a Brush.Parse("") crash.
        return ProtocolValueRules.Bounded(ValueKind.Brush, null, typeName, typeName);
    }

    // Walks the runtime type's base-type chain by full name only, never a compiled reference to
    // Avalonia.Data.BindingBase itself - its declaring assembly differs between lines.
    private static bool IsBindingBase(object value)
    {
        var runtimeType = value.GetType();

        for (var type = runtimeType; type is not null; type = type.BaseType)
        {
            if (type.FullName == "Avalonia.Data.BindingBase")
            {
                return true;
            }
        }

        // Avalonia.Data.IBinding exists only on 11.x (removed on 12.x); an 11.x-only custom
        // implementor would otherwise fall through to EncodeComplex, so this checks by FullName too.
        foreach (var iface in runtimeType.GetInterfaces())
        {
            if (iface.FullName == "Avalonia.Data.IBinding")
            {
                return true;
            }
        }

        return false;
    }

    private static ValueDto EncodeBinding(object value)
    {
        var typeName = value.GetType().Name;
        return ProtocolValueRules.Bounded(ValueKind.Binding, null, typeName, typeName);
    }

    private static ValueDto EncodeTemplate(object value)
    {
        var typeName = value.GetType().Name;
        return ProtocolValueRules.Bounded(ValueKind.Template, null, typeName, typeName);
    }

    private static ValueDto EncodeControlRef(Control control)
    {
        var typeName = control.GetType().Name;
        var summary = string.IsNullOrEmpty(control.Name) ? typeName : $"{typeName}#{control.Name}";
        return ProtocolValueRules.Bounded(ValueKind.ControlRef, null, typeName, summary);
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
            // placeholder summary, not abort the whole read - same contract as SafeText.
            enumerationError = $"<{ex.GetType().Name} while enumerating>";
        }
        finally
        {
            try
            {
                (enumerator as IDisposable)?.Dispose();
            }
            catch (Exception ex)
            {
                // A hostile Dispose() must degrade the same way a hostile MoveNext() does; collected
                // samples give way to the placeholder rather than silently swallowing a Dispose fault.
                enumerationError ??= $"<{ex.GetType().Name} while enumerating>";
            }
        }

        string body = enumerationError ?? $"first: {string.Join(", ", samples)}";
        string summary;
        if (enumerable is ICollection collection)
        {
            string countText;
            try
            {
                countText = collection.Count.ToString(CultureInfo.InvariantCulture);
            }
            catch (Exception ex)
            {
                // ICollection.Count is caller-supplied code too - degrade to a placeholder instead of
                // letting a throwing Count abort the whole Encode.
                countText = $"<{ex.GetType().Name}>";
            }

            summary = $"count: {countText}; {body}";
        }
        else
        {
            summary = body;
        }

        return ProtocolValueRules.Bounded(ValueKind.Collection, null, typeName, summary);
    }

    private static ValueDto EncodeComplex(object value)
    {
        var typeName = value.GetType().Name;
        return ProtocolValueRules.Bounded(
            ValueKind.Complex, ProtocolValueRules.SafeText(value), typeName, typeName);
    }

    // Each item's short text: invariant ToString, truncated to 32 chars - never a recursive
    // Encode() call (depth-1 rule).
    private static string ShortText(object? item)
    {
        if (item is null)
        {
            return "null";
        }

        var text = ProtocolValueRules.SafeText(item);

        return text.Length <= CollectionSampleLength ? text : text[..CollectionSampleLength];
    }

}
