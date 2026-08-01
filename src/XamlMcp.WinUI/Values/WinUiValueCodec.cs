using System.Collections;
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.WinUI.Values;

/// <summary>Bounded depth-one WinUI value projection and set-prop conversion.</summary>
public static class WinUiValueCodec
{
    /// <summary>Maximum wire text length.</summary>
    public const int MaxTextLength = ProtocolValueRules.MaxTextLength;

    private const int CollectionSampleCount = 3;
    private const int CollectionSampleLength = 32;

    /// <summary>Encodes a WinUI value without recursively serializing object graphs.</summary>
    public static ValueDto Encode(object? value)
        => value switch
        {
            null => new(ValueKind.Null, null, null, null, false),
            _ when ReferenceEquals(value, DependencyProperty.UnsetValue)
                => new(ValueKind.Unset, null, null, null, false),
            bool boolean => ProtocolValueRules.Bounded(
                ValueKind.Boolean, ProtocolValueRules.SafeText(boolean), nameof(Boolean), null),
            _ when ProtocolValueRules.IsNumericPrimitive(value.GetType())
                => ProtocolValueRules.Bounded(
                    ValueKind.Number, ProtocolValueRules.SafeText(value), value.GetType().Name, null),
            string text => ProtocolValueRules.Bounded(ValueKind.String, text, nameof(String), null),
            Enum member => ProtocolValueRules.Bounded(
                ValueKind.Enum, ProtocolValueRules.SafeText(member), member.GetType().Name, null),
            Color color => ProtocolValueRules.Bounded(ValueKind.Color, ColorText(color), nameof(Color), null),
            Brush brush => EncodeBrush(brush),
            Thickness thickness => ProtocolValueRules.Bounded(
                ValueKind.Thickness, ThicknessText(thickness), nameof(Thickness), null),
            Rect rect => ProtocolValueRules.Bounded(ValueKind.Rect, RectText(rect), nameof(Rect), null),
            Point point => ProtocolValueRules.Bounded(ValueKind.Point, PointText(point), nameof(Point), null),
            BindingBase => ReadOnly(ValueKind.Binding, value),
            FrameworkTemplate => ReadOnly(ValueKind.Template, value),
            FrameworkElement element => ProtocolValueRules.Bounded(
                ValueKind.ControlRef,
                null,
                element.GetType().Name,
                string.IsNullOrEmpty(element.Name)
                    ? element.GetType().Name
                    : $"{element.GetType().Name}#{element.Name}",
                false),
            IEnumerable enumerable => EncodeCollection(enumerable),
            _ => ProtocolValueRules.Bounded(
                ValueKind.Complex,
                ProtocolValueRules.SafeText(value),
                value.GetType().Name,
                value.GetType().Name),
        };

    /// <summary>Converts a writable wire value using invariant public WinUI shapes.</summary>
    public static object? ConvertForSet(ValueDto value, Type targetType)
        => ProtocolValueRules.ConvertForSet(value, targetType, ConvertFrameworkText);

    private static object? ConvertFrameworkText(string text, Type targetType)
    {
        if (targetType == typeof(Thickness))
        {
            var values = Components(text, 1, 2, 4);
            return values.Length switch
            {
                1 => new Thickness(values[0]),
                2 => new Thickness(values[0], values[1], values[0], values[1]),
                _ => new Thickness(values[0], values[1], values[2], values[3]),
            };
        }
        if (targetType == typeof(Point))
        {
            var values = Components(text, 2);
            return new Point(values[0], values[1]);
        }
        if (targetType == typeof(Rect))
        {
            var values = Components(text, 4);
            return new Rect(values[0], values[1], values[2], values[3]);
        }
        if (targetType == typeof(Color))
        {
            return ParseColor(text);
        }
        if (typeof(Brush).IsAssignableFrom(targetType))
        {
            return new SolidColorBrush(ParseColor(text));
        }
        if (targetType == typeof(Uri))
        {
            return new Uri(text, UriKind.RelativeOrAbsolute);
        }

        throw new InspectorRpcException(
            InspectorErrorCode.NotSettable,
            $"{targetType.Name} has no public invariant WinUI codec");
    }

    private static ValueDto EncodeBrush(Brush brush)
    {
        if (brush is SolidColorBrush solid)
        {
            var color = ColorText(solid.Color);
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
            try { (enumerator as IDisposable)?.Dispose(); }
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
        try { return collection.Count.ToString(CultureInfo.InvariantCulture); }
        catch (Exception exception) { return $"<{exception.GetType().Name}>"; }
    }

    private static ValueDto ReadOnly(ValueKind kind, object value)
        => ProtocolValueRules.Bounded(kind, null, value.GetType().Name, value.GetType().Name);

    private static double[] Components(string text, params int[] allowedCounts)
    {
        var values = text.Split(',', StringSplitOptions.TrimEntries)
            .Select(part => double.Parse(part, NumberStyles.Float, CultureInfo.InvariantCulture))
            .ToArray();
        if (!allowedCounts.Contains(values.Length))
        {
            throw new FormatException();
        }
        return values;
    }

    private static Color ParseColor(string text)
    {
        var hex = text.Trim().TrimStart('#');
        if (hex.Length == 6)
        {
            hex = "FF" + hex;
        }
        if (hex.Length != 8)
        {
            throw new FormatException();
        }
        return Color.FromArgb(
            byte.Parse(hex[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(hex[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(hex[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(hex[6..8], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    private static string ColorText(Color color)
        => $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";

    private static string ThicknessText(Thickness value)
        => string.Join(',', Invariant(value.Left), Invariant(value.Top), Invariant(value.Right), Invariant(value.Bottom));

    private static string RectText(Rect value)
        => string.Join(',', Invariant(value.X), Invariant(value.Y), Invariant(value.Width), Invariant(value.Height));

    private static string PointText(Point value)
        => string.Join(',', Invariant(value.X), Invariant(value.Y));

    private static string Invariant(double value) => value.ToString(CultureInfo.InvariantCulture);

}
