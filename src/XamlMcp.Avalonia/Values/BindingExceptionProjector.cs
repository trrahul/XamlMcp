using System.Collections;
using System.Globalization;
using XamlMcp.Protocol;

namespace XamlMcp.Avalonia.Values;

/// <summary>One response's shared, bounded exception projection budget.</summary>
internal sealed class BindingExceptionProjector
{
    private int _remainingNodes = BindingDiagnosticRules.MaxExceptionNodes;
    private int _remainingText = BindingDiagnosticRules.MaxExceptionTotalTextLength;
    private int _remainingDataEntries = BindingDiagnosticRules.MaxExceptionTotalDataEntries;

    internal BindingExceptionDto? Project(Exception exception)
    {
        // Capture the complete bounded core first: optional data on one aggregate branch
        // must not spend the text budget before another branch's exception is described.
        var core = ReadCore(exception, 0, new HashSet<Exception>(ReferenceEqualityComparer.Instance));
        return core is null ? null : Complete(core);
    }

    private PendingException? ReadCore(Exception exception, int depth, HashSet<Exception> ancestors)
    {
        if (_remainingNodes == 0 || _remainingText == 0
            || depth == BindingDiagnosticRules.MaxExceptionDepth || !ancestors.Add(exception))
        {
            return null;
        }

        _remainingNodes--;
        var truncated = false;
        var type = Bound(exception.GetType().FullName ?? exception.GetType().Name,
            BindingDiagnosticRules.MaxTextLength, ref truncated)!;
        // AggregateException.Message recursively formats every branch before our limits can apply.
        var message = exception is AggregateException { InnerExceptions.Count: > 0 } group
            ? Bound($"Inner exceptions: {group.InnerExceptions.Count}", BindingDiagnosticRules.MaxExceptionMessageLength, ref truncated)
            : ReadText(() => exception.Message, BindingDiagnosticRules.MaxExceptionMessageLength, ref truncated);
        var stackTrace = ReadText(() => exception.StackTrace, BindingDiagnosticRules.MaxExceptionStackTraceLength, ref truncated);
        var innerExceptions = new List<PendingException>();
        IReadOnlyList<Exception> children = exception is AggregateException aggregate
            ? aggregate.InnerExceptions
            : exception.InnerException is { } inner ? [inner] : [];

        foreach (var child in children)
        {
            var result = ReadCore(child, depth + 1, ancestors);
            if (result is null)
            {
                truncated = true;
                break;
            }
            innerExceptions.Add(result);
            truncated |= result.Truncated;
        }

        ancestors.Remove(exception);
        return new PendingException(exception, type, message, stackTrace, innerExceptions, truncated);
    }

    private BindingExceptionDto Complete(PendingException exception)
    {
        var innerExceptions = exception.InnerExceptions.Select(Complete).ToArray();
        var data = ReadData(exception.Source);
        var truncated = exception.Truncated || data.Unavailable || data.Truncated
            || innerExceptions.Any(inner => inner.Truncated);
        return new BindingExceptionDto(exception.Type, exception.Message, exception.StackTrace,
            innerExceptions, truncated) { Data = data };
    }

    private BindingExceptionDataDto ReadData(Exception exception)
    {
        var entries = new List<BindingExceptionDataEntryDto>();
        var unavailable = false;
        var truncated = false;
        IDictionaryEnumerator? enumerator = null;
        try
        {
            // Data is virtual, and both its getter and the dictionary implementation may be app code.
            enumerator = exception.Data.GetEnumerator();
            while (enumerator.MoveNext())
            {
                if (entries.Count == BindingDiagnosticRules.MaxExceptionDataEntries
                    || _remainingDataEntries == 0 || _remainingText == 0)
                {
                    truncated = true;
                    break;
                }

                var entry = enumerator.Entry;
                var key = ProjectDataValue(entry.Key, ref truncated);
                var value = ProjectDataValue(entry.Value, ref truncated);
                entries.Add(new BindingExceptionDataEntryDto(key, value));
                _remainingDataEntries--;
            }
        }
        catch
        {
            unavailable = true;
        }
        finally
        {
            try
            {
                (enumerator as IDisposable)?.Dispose();
            }
            catch
            {
                unavailable = true;
            }
        }

        return new BindingExceptionDataDto(entries, unavailable, truncated);
    }

    private BindingExceptionDataValueDto ProjectDataValue(object? value, ref bool truncated)
    {
        if (value is null)
        {
            return new BindingExceptionDataValueDto(null, null, false);
        }

        var omitted = false;
        var type = Bound(value.GetType().FullName ?? value.GetType().Name,
            BindingDiagnosticRules.MaxTextLength, ref omitted);
        var culture = CultureInfo.InvariantCulture;
        // Use an explicit scalar allowlist: IFormattable and arbitrary ToString implementations
        // can execute application code, and recursive ValueCodec projection has a separate budget.
        var text = value switch
        {
            string item => item,
            char item => item.ToString(),
            bool item => item ? "true" : "false",
            byte item => item.ToString(culture),
            sbyte item => item.ToString(culture),
            short item => item.ToString(culture),
            ushort item => item.ToString(culture),
            int item => item.ToString(culture),
            uint item => item.ToString(culture),
            long item => item.ToString(culture),
            ulong item => item.ToString(culture),
            nint item => item.ToString(culture),
            nuint item => item.ToString(culture),
            Int128 item => item.ToString(culture),
            UInt128 item => item.ToString(culture),
            Half item => item.ToString("R", culture),
            float item => item.ToString("R", culture),
            double item => item.ToString("R", culture),
            decimal item => item.ToString(culture),
            Enum item => item.ToString("G"),
            Guid item => item.ToString("D"),
            DateTime item => item.ToString("O", culture),
            DateTimeOffset item => item.ToString("O", culture),
            DateOnly item => item.ToString("O", culture),
            TimeOnly item => item.ToString("O", culture),
            TimeSpan item => item.ToString("c", culture),
            _ => null,
        };
        if (text is null)
        {
            omitted = true;
        }
        else
        {
            text = Bound(text, BindingDiagnosticRules.MaxExceptionDataValueLength, ref omitted);
        }

        truncated |= omitted;
        return new BindingExceptionDataValueDto(type, text, omitted);
    }

    private string? ReadText(Func<string?> read, int limit, ref bool truncated)
    {
        try
        {
            return Bound(read(), limit, ref truncated);
        }
        catch
        {
            // Exception.Message and StackTrace are virtual and can be implemented by the app.
            truncated = true;
            return null;
        }
    }

    private string? Bound(string? value, int limit, ref bool truncated)
    {
        if (value is null)
        {
            return null;
        }

        limit = Math.Min(limit, _remainingText);
        string? result;
        if (value.Length <= limit)
        {
            result = value;
        }
        else
        {
            truncated = true;
            result = limit > 0 ? ProtocolText.TruncateDisplay(value, limit - 1) : null;
        }
        _remainingText -= result?.Length ?? 0;
        return result;
    }

    private sealed record PendingException(
        Exception Source,
        string Type,
        string? Message,
        string? StackTrace,
        IReadOnlyList<PendingException> InnerExceptions,
        bool Truncated);
}
