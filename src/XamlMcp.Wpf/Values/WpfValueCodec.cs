using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Nodes;

namespace XamlMcp.Wpf.Values;

/// <summary>Bounded depth-one WPF value projection and set-prop conversion.</summary>
public static class WpfValueCodec
{
    /// <summary>Maximum wire text length.</summary>
    public const int MaxTextLength = ProtocolValueRules.MaxTextLength;

    private const int CollectionSampleCount = 3;
    private const int CollectionSampleLength = 32;

    /// <summary>Encodes a WPF value without recursively serializing object graphs.</summary>
    public static ValueDto Encode(object? value)
        => value switch
        {
            null => new(ValueKind.Null, null, null, null, false),
            _ when ReferenceEquals(value, DependencyProperty.UnsetValue)
                => new(ValueKind.Unset, null, null, null, false),
            bool boolean => ProtocolValueRules.Bounded(ValueKind.Boolean, ProtocolValueRules.SafeText(boolean), nameof(Boolean), null),
            _ when ProtocolValueRules.IsNumericPrimitive(value.GetType())
                => ProtocolValueRules.Bounded(ValueKind.Number, ProtocolValueRules.SafeText(value), value.GetType().Name, null),
            string text => ProtocolValueRules.Bounded(ValueKind.String, text, nameof(String), null),
            Enum member => ProtocolValueRules.Bounded(ValueKind.Enum, ProtocolValueRules.SafeText(member), member.GetType().Name, null),
            Color color => ProtocolValueRules.Bounded(
                ValueKind.Color,
                color.ToString(CultureInfo.InvariantCulture),
                nameof(Color),
                null),
            Brush brush => EncodeBrush(brush),
            Thickness thickness => ProtocolValueRules.Bounded(
                ValueKind.Thickness, InvariantConvert(thickness), nameof(Thickness), null),
            Rect rect => ProtocolValueRules.Bounded(ValueKind.Rect, InvariantConvert(rect), nameof(Rect), null),
            Point point => ProtocolValueRules.Bounded(ValueKind.Point, InvariantConvert(point), nameof(Point), null),
            BindingBase or BindingExpressionBase => ReadOnly(ValueKind.Binding, value),
            FrameworkTemplate => ReadOnly(ValueKind.Template, value),
            FrameworkElement element => ProtocolValueRules.Bounded(
                ValueKind.ControlRef,
                null,
                element.GetType().Name,
                WpfNodeText.Describe(element),
                false),
            IEnumerable enumerable => EncodeCollection(enumerable),
            _ => ProtocolValueRules.Bounded(
                ValueKind.Complex,
                ProtocolValueRules.SafeText(value),
                value.GetType().Name,
                value.GetType().Name),
        };

    /// <summary>Converts a writable wire value through public invariant type converters.</summary>
    public static object? ConvertForSet(ValueDto value, Type targetType)
        => ProtocolValueRules.ConvertForSet(value, targetType, ConvertFrameworkText);

    private static object? ConvertFrameworkText(string text, Type targetType)
    {
        var converter = TypeDescriptor.GetConverter(targetType);
        if (!converter.CanConvertFrom(typeof(string)))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.NotSettable,
                $"{targetType.Name} has no public invariant string converter");
        }

        return converter.ConvertFromInvariantString(text);
    }

    private static ValueDto EncodeBrush(Brush brush)
    {
        if (brush is SolidColorBrush solid)
        {
            var color = solid.Color.ToString(CultureInfo.InvariantCulture);
            return ProtocolValueRules.Bounded(
                ValueKind.Brush,
                color,
                brush.GetType().Name,
                $"{color}, opacity {solid.Opacity.ToString(CultureInfo.InvariantCulture)}");
        }
        return ProtocolValueRules.Bounded(
            ValueKind.Brush, null, brush.GetType().Name, brush.GetType().Name);
    }

    private static ValueDto EncodeCollection(IEnumerable enumerable)
    {
        var samples = new List<string>(CollectionSampleCount);
        string? failure = null;
        IEnumerator? enumerator = null;
        try
        {
            enumerator = enumerable.GetEnumerator();
            while (samples.Count < CollectionSampleCount && enumerator.MoveNext())
            {
                var sample = enumerator.Current is null
                    ? "null"
                    : ProtocolValueRules.SafeText(enumerator.Current);
                samples.Add(sample.Length <= CollectionSampleLength
                    ? sample
                    : sample[..CollectionSampleLength]);
            }
        }
        catch (Exception exception)
        {
            failure = $"<{exception.GetType().Name} while enumerating>";
        }
        finally
        {
            try
            {
                (enumerator as IDisposable)?.Dispose();
            }
            catch (Exception exception)
            {
                failure ??= $"<{exception.GetType().Name} while enumerating>";
            }
        }

        var body = failure ?? $"first: {string.Join(", ", samples)}";
        var summary = enumerable is ICollection collection
            ? $"count: {SafeCount(collection)}; {body}"
            : body;
        return ProtocolValueRules.Bounded(
            ValueKind.Collection, null, enumerable.GetType().Name, summary);
    }

    private static string SafeCount(ICollection collection)
    {
        try
        {
            return collection.Count.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception exception)
        {
            return $"<{exception.GetType().Name}>";
        }
    }

    private static ValueDto ReadOnly(ValueKind kind, object value)
        => ProtocolValueRules.Bounded(kind, null, value.GetType().Name, value.GetType().Name);

    private static string InvariantConvert(object value)
    {
        try
        {
            var converter = TypeDescriptor.GetConverter(value.GetType());
            return converter.ConvertToInvariantString(value) ?? string.Empty;
        }
        catch (Exception)
        {
            return ProtocolValueRules.SafeText(value);
        }
    }

}
