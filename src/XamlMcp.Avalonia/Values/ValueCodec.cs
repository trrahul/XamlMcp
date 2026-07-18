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
    public const int MaxTextLength = 256;

    // First 3 items of a collection summary; each item's own short text is capped independently
    // (never via Encode - collections never recurse into the full codec).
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
            global::Avalonia.Thickness thickness
                => Bounded(ValueKind.Thickness, SafeToString(thickness), nameof(global::Avalonia.Thickness), null),
            global::Avalonia.Rect rect => Bounded(ValueKind.Rect, SafeToString(rect), nameof(global::Avalonia.Rect), null),
            global::Avalonia.Point point => Bounded(ValueKind.Point, SafeToString(point), nameof(global::Avalonia.Point), null),
            // Avalonia.Data.BindingBase's declaring assembly differs by line (11.x: Avalonia.Markup.dll,
            // 12.x: Avalonia.Base.dll); a compiled type reference throws TypeLoadException on the other line.
            _ when IsBindingBase(value) => EncodeBinding(value),
            // Avalonia.Styling.ITemplate doesn't cover ITemplate<TParam,TControl> (IDataTemplate has
            // no common base with it), so both branches must be checked.
            ITemplate or IDataTemplate => EncodeTemplate(value),
            Control control => EncodeControlRef(control),
            IEnumerable enumerable => EncodeCollection(enumerable),
            _ => EncodeComplex(value),
        };

    /// <summary>Converts the wire value to targetType for set-prop; throws NotSettable or InvalidQuery on failure.</summary>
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

        if (value.Kind == ValueKind.Null)
        {
            // Non-nullable value types must reject null with a wire error rather than falling through
            // to text conversion, where empty Text silently became "" or crashed a Parse call.
            if (!targetType.IsValueType || Nullable.GetUnderlyingType(targetType) is not null)
            {
                return null;
            }

            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, $"cannot assign null to non-nullable {targetType.Name}");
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

        if (text.Length == 0 && targetType != typeof(string))
        {
            // Empty string is valid for a string property, but every other conversion path parses
            // structured text - empty/null Text here (e.g. re-submitting a gradient brush's DTO) must not reach Parse("").
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, $"no text form to convert for kind '{value.Kind}'");
        }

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

        return TypeDescriptor.GetConverter(targetType).ConvertFromInvariantString(text);
    }

    private static ValueDto EncodeNumber(object value)
        => Bounded(ValueKind.Number, SafeToString(value), value.GetType().Name, null);

    private static ValueDto EncodeBrush(IBrush brush)
    {
        var typeName = brush.GetType().Name;

        if (brush is ISolidColorBrush solid)
        {
            var summary = $"{SafeToString(solid.Color)}, opacity {SafeToString(solid.Opacity)}";
            // Text must round-trip through ConvertForSet/Brush.Parse; explicit #AARRGGBB hex avoids
            // Color.ToString() returning a known-color name instead of hex for exact matches.
            var text = $"#{solid.Color.ToUInt32():x8}";
            return Bounded(ValueKind.Brush, text, typeName, summary);
        }

        // Non-solid brushes have no text form to round-trip; ConvertForSet's empty-Text guard turns
        // a re-submit into InvalidQuery instead of a Brush.Parse("") crash.
        return Bounded(ValueKind.Brush, null, typeName, typeName);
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

        return Bounded(ValueKind.Collection, null, typeName, summary);
    }

    private static ValueDto EncodeComplex(object value)
    {
        var typeName = value.GetType().Name;
        return Bounded(ValueKind.Complex, SafeToString(value), typeName, typeName);
    }

    // Each item's short text: invariant ToString, truncated to 32 chars - never a recursive
    // Encode() call (depth-1 rule).
    private static string ShortText(object? item)
    {
        if (item is null)
        {
            return "null";
        }

        var text = SafeToString(item);

        return text.Length <= CollectionSampleLength ? text : text[..CollectionSampleLength];
    }

    // Values come from the inspected app, not this process - a throwing or null-returning
    // ToString() must degrade to a placeholder naming the exception type, not abort the read.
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
