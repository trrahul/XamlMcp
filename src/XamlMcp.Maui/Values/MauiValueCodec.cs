using System.Collections;
using System.Globalization;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Maui.Values;

/// <summary>Bounded depth-one MAUI value projection and mutation conversion.</summary>
public static class MauiValueCodec
{
    private const int CollectionSampleCount = 3;
    private const int CollectionSampleLength = 32;

    /// <summary>Encodes a MAUI value without serializing object graphs.</summary>
    public static ValueDto Encode(object? value)
        => value switch
        {
            null => new(ValueKind.Null, null, null, null, false),
            bool boolean => Bounded(ValueKind.Boolean, boolean, nameof(Boolean)),
            _ when ProtocolValueRules.IsNumericPrimitive(value.GetType())
                => Bounded(ValueKind.Number, value, value.GetType().Name),
            string text => ProtocolValueRules.Bounded(ValueKind.String, text, nameof(String), null),
            Enum member => Bounded(ValueKind.Enum, member, member.GetType().Name),
            Color color => ProtocolValueRules.Bounded(
                ValueKind.Color,
                ColorText(color),
                nameof(Color),
                null),
            SolidColorBrush brush => ProtocolValueRules.Bounded(
                ValueKind.Brush,
                ColorText(brush.Color),
                brush.GetType().Name,
                ColorText(brush.Color)),
            Brush brush => ReadOnly(ValueKind.Brush, brush),
            Thickness thickness => ProtocolValueRules.Bounded(
                ValueKind.Thickness,
                Numbers(thickness.Left, thickness.Top, thickness.Right, thickness.Bottom),
                nameof(Thickness),
                null),
            Rect rect => ProtocolValueRules.Bounded(
                ValueKind.Rect,
                Numbers(rect.X, rect.Y, rect.Width, rect.Height),
                nameof(Rect),
                null),
            Point point => ProtocolValueRules.Bounded(
                ValueKind.Point,
                Numbers(point.X, point.Y),
                nameof(Point),
                null),
            BindingBase => ReadOnly(ValueKind.Binding, value),
            DataTemplate => ReadOnly(ValueKind.Template, value),
            IVisualTreeElement element => ProtocolValueRules.Bounded(
                ValueKind.ControlRef,
                null,
                element.GetType().Name,
                element.GetType().Name),
            IEnumerable enumerable => EncodeCollection(enumerable),
            _ => ProtocolValueRules.Bounded(
                ValueKind.Complex,
                ProtocolValueRules.SafeText(value),
                value.GetType().Name,
                value.GetType().Name),
        };

    /// <summary>Converts a supported wire value for a public MAUI property.</summary>
    public static object? ConvertForSet(ValueDto value, Type targetType)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(targetType);
        if (value.Kind is ValueKind.Binding or ValueKind.Template or ValueKind.ControlRef
            or ValueKind.Collection or ValueKind.Complex or ValueKind.Brush)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.NotSettable,
                $"kind '{value.Kind}' has no MAUI mutation codec");
        }
        if (value.Kind == ValueKind.Unset)
        {
            throw new InvalidOperationException("The property service handles Unset through ClearValue.");
        }
        if (value.Kind == ValueKind.Null)
        {
            if (!targetType.IsValueType || Nullable.GetUnderlyingType(targetType) is not null)
            {
                return null;
            }
            throw Invalid(targetType);
        }

        var nullable = Nullable.GetUnderlyingType(targetType);
        if (nullable is not null)
        {
            targetType = nullable;
        }
        var text = value.Text;
        if (text is null || (text.Length == 0 && targetType != typeof(string)))
        {
            throw Invalid(targetType);
        }

        try
        {
            if (targetType == typeof(string))
            {
                return text;
            }
            if (targetType == typeof(bool))
            {
                return bool.Parse(text);
            }
            if (targetType.IsEnum)
            {
                return Enum.Parse(targetType, text, ignoreCase: true);
            }
            if (ProtocolValueRules.IsNumericPrimitive(targetType))
            {
                return Convert.ChangeType(text, targetType, CultureInfo.InvariantCulture);
            }
            if (targetType == typeof(Color))
            {
                return Color.FromArgb(text);
            }
            if (targetType == typeof(Thickness))
            {
                var values = ParseNumbers(text, 4, targetType);
                return new Thickness(values[0], values[1], values[2], values[3]);
            }
            if (targetType == typeof(Rect))
            {
                var values = ParseNumbers(text, 4, targetType);
                return new Rect(values[0], values[1], values[2], values[3]);
            }
            if (targetType == typeof(Point))
            {
                var values = ParseNumbers(text, 2, targetType);
                return new Point(values[0], values[1]);
            }
        }
        catch (InspectorRpcException)
        {
            throw;
        }
        catch (Exception)
        {
            throw Invalid(targetType);
        }

        throw new InspectorRpcException(
            InspectorErrorCode.NotSettable,
            $"{targetType.Name} has no MAUI mutation codec");
    }

    private static ValueDto Bounded(ValueKind kind, object value, string typeName)
        => ProtocolValueRules.Bounded(
            kind,
            ProtocolValueRules.SafeText(value),
            typeName,
            null);

    private static ValueDto ReadOnly(ValueKind kind, object value)
        => ProtocolValueRules.Bounded(kind, null, value.GetType().Name, value.GetType().Name);

    private static string ColorText(Color color)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"#{Byte(color.Alpha):X2}{Byte(color.Red):X2}{Byte(color.Green):X2}{Byte(color.Blue):X2}");

    private static byte Byte(float component)
        => (byte)Math.Round(Math.Clamp(component, 0, 1) * 255, MidpointRounding.AwayFromZero);

    private static string Numbers(params double[] values)
        => string.Join(",", values.Select(value => value.ToString(CultureInfo.InvariantCulture)));

    private static double[] ParseNumbers(string text, int count, Type targetType)
    {
        var parts = text.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length != count)
        {
            throw Invalid(targetType);
        }
        return parts.Select(part => double.Parse(part, CultureInfo.InvariantCulture)).ToArray();
    }

    private static ValueDto EncodeCollection(IEnumerable enumerable)
    {
        var samples = new List<string>(CollectionSampleCount);
        try
        {
            foreach (var item in enumerable)
            {
                var text = item is null ? "null" : ProtocolValueRules.SafeText(item);
                samples.Add(text.Length <= CollectionSampleLength
                    ? text
                    : text[..CollectionSampleLength]);
                if (samples.Count == CollectionSampleCount)
                {
                    break;
                }
            }
        }
        catch (Exception exception)
        {
            samples.Add($"<{exception.GetType().Name} while enumerating>");
        }

        var count = enumerable is ICollection collection
            ? $"count: {collection.Count}; "
            : string.Empty;
        return ProtocolValueRules.Bounded(
            ValueKind.Collection,
            null,
            enumerable.GetType().Name,
            $"{count}first: {string.Join(", ", samples)}");
    }

    private static InspectorRpcException Invalid(Type targetType)
        => new(
            InspectorErrorCode.InvalidQuery,
            $"value is not a valid invariant {targetType.Name}");
}
