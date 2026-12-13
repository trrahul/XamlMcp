using XamlMcp.Protocol;

namespace XamlMcp.Avalonia.Values;

/// <summary>One response's shared, bounded exception projection budget.</summary>
internal sealed class BindingExceptionProjector
{
    private int _remainingNodes = BindingDiagnosticRules.MaxExceptionNodes;
    private int _remainingText = BindingDiagnosticRules.MaxExceptionTotalTextLength;

    internal BindingExceptionDto? Project(Exception exception)
        => Project(exception, 0, new HashSet<Exception>(ReferenceEqualityComparer.Instance));

    private BindingExceptionDto? Project(Exception exception, int depth, HashSet<Exception> ancestors)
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
        var message = ReadText(() => exception.Message, BindingDiagnosticRules.MaxExceptionMessageLength, ref truncated);
        var stackTrace = ReadText(() => exception.StackTrace, BindingDiagnosticRules.MaxExceptionStackTraceLength, ref truncated);
        var innerExceptions = new List<BindingExceptionDto>();
        IReadOnlyList<Exception> children = exception is AggregateException aggregate
            ? aggregate.InnerExceptions
            : exception.InnerException is { } inner ? [inner] : [];

        foreach (var child in children)
        {
            var result = Project(child, depth + 1, ancestors);
            if (result is null)
            {
                truncated = true;
                break;
            }
            innerExceptions.Add(result);
            truncated |= result.Truncated;
        }

        ancestors.Remove(exception);
        return new BindingExceptionDto(type, message, stackTrace, innerExceptions, truncated);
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
}
