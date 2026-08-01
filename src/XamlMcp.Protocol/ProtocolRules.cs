using System.Globalization;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Protocol;

/// <summary>Framework-neutral bounds and UTF-16-safe text projection rules.</summary>
public static class ProtocolText
{
    /// <summary>Maximum retained UTF-16 units in a display projection.</summary>
    public const int DisplayLength = 256;

    /// <summary>Returns a bounded display prefix and never strands a high surrogate.</summary>
    public static string? TruncateDisplay(string? text, int maximumLength = DisplayLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumLength);
        if (text is null || text.Length <= maximumLength)
        {
            return text;
        }

        var cut = SafePrefixLength(text, maximumLength);
        return string.Concat(text.AsSpan(0, cut), "…");
    }

    internal static int SafePrefixLength(string text, int maximumLength)
    {
        var cut = Math.Min(text.Length, maximumLength);
        if (cut > 0 && char.IsHighSurrogate(text[cut - 1]))
        {
            cut--;
        }
        return cut;
    }
}

/// <summary>Framework-neutral bounds and defaults for the observe cycle (settle window, snapshot mode).</summary>
public static class ProtocolObserveRules
{
    /// <summary>Ceiling on the per-call settle window, in ms.</summary>
    public const int MaxSettleMs = 5000;

    /// <summary>Default settle window when the caller omits it, in ms.</summary>
    public const int DefaultSettleMs = 250;

    /// <summary>Default snapshot mode when the caller omits it.</summary>
    public const string DefaultSnapshot = "none";

    /// <summary>Returns the settle duration to actually wait: 0 when observation is disabled, else the
    /// requested value clamped to 0..<see cref="MaxSettleMs"/> (defaulting to <see cref="DefaultSettleMs"/>
    /// when unset).</summary>
    public static int EffectiveSettleMs(ObserveOptionsDto? options)
        => options is { Enabled: false } ? 0
         : Math.Clamp(options?.SettleMs ?? DefaultSettleMs, 0, MaxSettleMs);
}

/// <summary>Framework-neutral limits and text rules for change digests.</summary>
public static class ProtocolDigestRules
{
    /// <summary>Maximum retained entries in each digest category.</summary>
    public const int MaxEntriesPerCategory = 20;

    /// <summary>The correlation warning carried by every digest.</summary>
    public const string AttributionNote =
        "Changes are correlated by settle window, not proven causality: unrelated app "
        + "activity (timers, async work) inside the window is reported too.";

    /// <summary>Bounds two unequal display values while keeping a difference beyond the shared prefix visible.</summary>
    public static (string? Old, string? New) DivergentDisplayPair(
        string? before,
        string? after,
        int maximumLength = ProtocolText.DisplayLength)
    {
        var oldText = ProtocolText.TruncateDisplay(before, maximumLength);
        var newText = ProtocolText.TruncateDisplay(after, maximumLength);
        if (!string.Equals(oldText, newText, StringComparison.Ordinal)
            || before is null
            || after is null
            || string.Equals(before, after, StringComparison.Ordinal))
        {
            return (oldText, newText);
        }

        var divergence = FirstDifference(before, after);
        return (
            WindowFrom(before, divergence, maximumLength),
            WindowFrom(after, divergence, maximumLength));
    }

    private static int FirstDifference(string before, string after)
    {
        var shared = Math.Min(before.Length, after.Length);
        for (var index = 0; index < shared; index++)
        {
            if (before[index] != after[index])
            {
                return index;
            }
        }
        return shared;
    }

    private static string WindowFrom(string text, int start, int maximumLength)
    {
        if (start > 0 && start < text.Length && char.IsLowSurrogate(text[start]))
        {
            start--;
        }
        var remaining = text[start..];
        return "…" + ProtocolText.TruncateDisplay(remaining, maximumLength);
    }
}

/// <summary>Framework-neutral ceilings shared by every agent's screenshot, render-hash, and
/// asset RPCs (finding 50).</summary>
public static class ResponseLimits
{
    // A client's MaxBytes can only lower this cap, never raise it.
    /// <summary>Server-side ceiling on bytes read per call, regardless of the caller's requested MaxBytes.</summary>
    public const int MaxBytes = 8 * 1024 * 1024;

    /// <summary>Maximum pixels along either dimension of a captured or hashed bitmap.</summary>
    public const int MaxSidePixels = 8192;

    /// <summary>Maximum total pixels (width * height) of a captured or hashed bitmap.</summary>
    public const int MaxTotalPixels = 16_777_216;
}

/// <summary>Framework-neutral rules for bounded wire values.</summary>
public static class ProtocolValueRules
{
    /// <summary>Maximum retained UTF-16 units in <see cref="ValueDto.Text"/>.</summary>
    public const int MaxTextLength = 256;

    /// <summary>Formats an inspected value invariantly and contains hostile ToString implementations.</summary>
    public static string SafeText(object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        try
        {
            return value is IFormattable formattable
                ? formattable.ToString(null, CultureInfo.InvariantCulture) ?? string.Empty
                : value.ToString() ?? string.Empty;
        }
        catch (Exception exception)
        {
            return $"<{exception.GetType().Name} in ToString()>";
        }
    }

    /// <summary>Returns whether the type is one of the numeric primitives supported by the wire codec.</summary>
    public static bool IsNumericPrimitive(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type == typeof(byte) || type == typeof(sbyte)
            || type == typeof(short) || type == typeof(ushort)
            || type == typeof(int) || type == typeof(uint)
            || type == typeof(long) || type == typeof(ulong)
            || type == typeof(float) || type == typeof(double)
            || type == typeof(decimal);
    }

    /// <summary>
    /// Converts a writable wire value through the mutation policy shared by every XAML agent,
    /// delegating only framework-native target types to <paramref name="convertFrameworkValue"/>.
    /// </summary>
    /// <param name="value">The bounded wire value supplied by the client.</param>
    /// <param name="targetType">The public property type receiving the value.</param>
    /// <param name="convertFrameworkValue">
    /// Converts non-primitive text for framework-native target types and throws
    /// <see cref="InspectorRpcException"/> with <see cref="InspectorErrorCode.NotSettable"/> when
    /// the target has no public mutation codec.
    /// </param>
    /// <param name="isAdditionalReadOnlyKind">
    /// Optional framework policy for kinds that are read-only beyond the shared set.
    /// </param>
    /// <returns>The converted property value, or <see langword="null"/> when permitted.</returns>
    /// <exception cref="InspectorRpcException">
    /// The kind is read-only, the target is unsupported, or the text cannot be converted.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <see cref="ValueKind.Unset"/> reaches the codec instead of being handled by ClearValue.
    /// </exception>
    public static object? ConvertForSet(
        ValueDto value,
        Type targetType,
        Func<string, Type, object?> convertFrameworkValue,
        Func<ValueKind, bool>? isAdditionalReadOnlyKind = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(targetType);
        ArgumentNullException.ThrowIfNull(convertFrameworkValue);

        if (value.Kind is ValueKind.Binding or ValueKind.Template or ValueKind.ControlRef
            or ValueKind.Collection or ValueKind.Complex
            || isAdditionalReadOnlyKind?.Invoke(value.Kind) == true)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.NotSettable,
                $"kind '{value.Kind}' has no mutation codec");
        }

        if (value.Kind == ValueKind.Unset)
        {
            throw new InvalidOperationException(
                "The property service handles Unset through ClearValue.");
        }

        if (value.Kind == ValueKind.Null)
        {
            if (!targetType.IsValueType || Nullable.GetUnderlyingType(targetType) is not null)
            {
                return null;
            }

            throw InvalidMutation(targetType);
        }

        var nullableType = Nullable.GetUnderlyingType(targetType);
        if (nullableType is not null)
        {
            if (string.IsNullOrEmpty(value.Text))
            {
                return null;
            }

            targetType = nullableType;
        }

        var text = value.Text;
        if (text is null
            || (text.Length == 0 && targetType != typeof(string) && targetType != typeof(object)))
        {
            throw InvalidMutation(targetType);
        }

        try
        {
            if (targetType == typeof(string) || targetType == typeof(object))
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

            if (IsNumericPrimitive(targetType))
            {
                return Convert.ChangeType(text, targetType, CultureInfo.InvariantCulture);
            }

            return convertFrameworkValue(text, targetType);
        }
        catch (InspectorRpcException)
        {
            throw;
        }
        catch (Exception)
        {
            throw InvalidMutation(targetType);
        }
    }

    /// <summary>Builds a bounded value DTO without splitting a UTF-16 surrogate pair.</summary>
    public static ValueDto Bounded(
        ValueKind kind,
        string? text,
        string? typeName,
        string? summary,
        bool truncated = false,
        int maximumLength = MaxTextLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumLength);
        if (text is null || text.Length <= maximumLength)
        {
            return new ValueDto(kind, text, typeName, summary, truncated);
        }

        var cut = ProtocolText.SafePrefixLength(text, maximumLength);
        return new ValueDto(kind, text[..cut], typeName, summary, true);
    }

    private static InspectorRpcException InvalidMutation(Type targetType)
        => new(
            InspectorErrorCode.InvalidQuery,
            $"value is not a valid invariant {targetType.Name}");
}
