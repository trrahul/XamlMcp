using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Agent.Hosting;

/// <summary>Evaluates framework-neutral wait conditions against coherent probe observations.</summary>
public static class WaitConditions
{
    private const int MinimumTimeoutMs = 1;
    private const int MaximumTimeoutMs = 30_000;
    private const int MinimumPollIntervalMs = 10;
    private const int MaximumPollIntervalMs = 1_000;

    /// <summary>Returns whether one observed state satisfies the requested condition.</summary>
    public static bool IsSatisfied(WaitForRequest request, WaitObservedStateDto observed)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(observed);
        Validate(request);

        return IsSatisfiedValidated(request, observed);
    }

    internal static bool IsSatisfiedValidated(WaitForRequest request, WaitObservedStateDto observed)
    {
        return request.Condition switch
        {
            WaitCondition.Exists => observed.Exists,
            WaitCondition.NotExists => observed.TotalMatches == 0,
            WaitCondition.Visible => observed.Exists && observed.Visible == true,
            WaitCondition.Enabled => observed.Exists && observed.Enabled == true,
            WaitCondition.Focused => observed.Exists && observed.Focused == true,
            WaitCondition.Property => observed.Exists && PropertySatisfied(request.Property, observed.PropertyValue),
            _ => throw Invalid($"unknown wait condition '{request.Condition}'"),
        };
    }

    internal static void Validate(WaitForRequest request)
    {
        if (request.TimeoutMs is < MinimumTimeoutMs or > MaximumTimeoutMs)
        {
            throw Invalid($"timeoutMs must be between {MinimumTimeoutMs} and {MaximumTimeoutMs}");
        }
        if (request.PollIntervalMs is < MinimumPollIntervalMs or > MaximumPollIntervalMs)
        {
            throw Invalid(
                $"pollIntervalMs must be between {MinimumPollIntervalMs} and {MaximumPollIntervalMs}");
        }
        if (request.PollIntervalMs > request.TimeoutMs)
        {
            throw Invalid("pollIntervalMs must not exceed timeoutMs");
        }
        if (!Enum.IsDefined(request.Condition))
        {
            throw Invalid($"unknown wait condition '{request.Condition}'");
        }
        if (request.Condition == WaitCondition.Property && request.Property is null)
        {
            throw Invalid("property wait requires a property predicate");
        }
        if (request.Condition != WaitCondition.Property && request.Property is not null)
        {
            throw Invalid("property predicate is valid only for a property wait");
        }
        if (request.Property is { } predicate)
        {
            ValidatePredicate(predicate);
        }
    }

    private static void ValidatePredicate(WaitPropertyPredicateDto predicate)
    {
        if (string.IsNullOrWhiteSpace(predicate.Name))
        {
            throw Invalid("property predicate name must not be empty");
        }
        if (!Enum.IsDefined(predicate.Operator))
        {
            throw Invalid($"unknown property operator '{predicate.Operator}'");
        }
        if (predicate.Value is not { } value)
        {
            throw Invalid("property predicate requires a value");
        }
        if (!IsComparableKind(value.Kind))
        {
            throw Invalid($"property predicate does not support value kind '{value.Kind}'");
        }
        if (value.Truncated)
        {
            throw Invalid("property predicate value must not be truncated");
        }
        if (value.Kind != ValueKind.Null && value.Text is null)
        {
            throw Invalid($"property predicate value kind '{value.Kind}' requires text");
        }
        if (predicate.Operator == WaitPropertyOperator.Contains && !IsStringLike(value.Kind))
        {
            throw Invalid("contains requires a string-like property value");
        }
    }

    private static bool PropertySatisfied(WaitPropertyPredicateDto? predicate, ValueDto? observed)
    {
        if (predicate is null) throw Invalid("property wait requires a property predicate");
        if (observed is null) return false;
        if (observed.Truncated)
        {
            throw Invalid(
                $"property '{predicate.Name}' produced a truncated value; use a narrower property value before waiting");
        }

        return predicate.Operator switch
        {
            WaitPropertyOperator.Equals => SemanticallyEqual(observed, predicate.Value),
            WaitPropertyOperator.NotEquals => !SemanticallyEqual(observed, predicate.Value),
            WaitPropertyOperator.Contains => Contains(observed, predicate.Value),
            _ => throw Invalid($"unknown property operator '{predicate.Operator}'"),
        };
    }

    private static bool Contains(ValueDto observed, ValueDto expected)
    {
        return observed.Text?.Contains(expected.Text ?? string.Empty, StringComparison.Ordinal) == true;
    }

    private static bool SemanticallyEqual(ValueDto observed, ValueDto expected)
    {
        if (observed.Kind != expected.Kind || observed.Truncated) return false;
        return observed.Kind == ValueKind.Null
            || string.Equals(observed.Text, expected.Text, StringComparison.Ordinal);
    }

    private static bool IsComparableKind(ValueKind kind)
        => kind is ValueKind.Null
            or ValueKind.Boolean
            or ValueKind.Number
            or ValueKind.String
            or ValueKind.Enum
            or ValueKind.Color
            or ValueKind.Brush
            or ValueKind.Thickness
            or ValueKind.Rect
            or ValueKind.Point;

    private static bool IsStringLike(ValueKind kind)
        => kind is ValueKind.String or ValueKind.Enum or ValueKind.Color;

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);
}

/// <summary>Runs deterministic polling outside framework dispatcher boundaries.</summary>
public sealed class WaitForCoordinator
{
    private readonly TimeProvider _clock;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    /// <summary>Creates a coordinator backed by the system monotonic clock.</summary>
    public WaitForCoordinator()
        : this(
            TimeProvider.System,
            static (duration, cancellationToken) => Task.Delay(duration, cancellationToken))
    {
    }

    internal WaitForCoordinator(
        TimeProvider clock,
        Func<TimeSpan, CancellationToken, Task> delay)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _delay = delay ?? throw new ArgumentNullException(nameof(delay));
    }

    /// <summary>Polls until the condition succeeds, the timeout expires, or cancellation is requested.</summary>
    public async Task<WaitForResult> RunAsync(
        WaitForRequest request,
        Func<CancellationToken, Task<WaitObservedStateDto>> probe,
        CancellationToken cancellationToken,
        Func<CancellationToken, Task<WaitObservedStateDto>>? finalProbe = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(probe);
        WaitConditions.Validate(request);

        var timeout = TimeSpan.FromMilliseconds(request.TimeoutMs);
        var interval = TimeSpan.FromMilliseconds(request.PollIntervalMs);
        var started = _clock.GetTimestamp();
        var polls = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var observed = await probe(cancellationToken).ConfigureAwait(false);
            polls++;
            if (WaitConditions.IsSatisfiedValidated(request, observed)) return WaitForResult.Success(observed);

            var elapsed = _clock.GetElapsedTime(started, _clock.GetTimestamp());
            if (elapsed >= timeout)
            {
                if (finalProbe is not null)
                {
                    observed = await finalProbe(cancellationToken).ConfigureAwait(false);
                    polls++;
                    if (WaitConditions.IsSatisfiedValidated(request, observed))
                    {
                        return WaitForResult.Success(observed);
                    }
                }
                throw new InspectorRpcException(
                    InspectorErrorCode.OutcomeIndeterminate,
                    $"wait timed out after {request.TimeoutMs} ms",
                    new WaitTimeoutDetailsDto(request.TimeoutMs, polls, observed));
            }

            var nextDelay = interval <= timeout - elapsed ? interval : timeout - elapsed;
            await _delay(nextDelay, cancellationToken).ConfigureAwait(false);
        }
    }
}
