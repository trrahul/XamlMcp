using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Agent.Hosting;

/// <summary>Evaluates framework-neutral wait conditions against coherent probe observations.</summary>
public static class WaitConditions
{
    /// <summary>Returns whether one observed state satisfies the requested condition.</summary>
    public static bool IsSatisfied(WaitForRequest request, WaitObservedStateDto observed)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(observed);
        Validate(request);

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
    }

    private static bool PropertySatisfied(WaitPropertyPredicateDto? predicate, ValueDto? observed)
    {
        if (predicate is null) throw Invalid("property wait requires a property predicate");
        if (observed is null) return false;

        return predicate.Operator switch
        {
            WaitPropertyOperator.Equals => observed == predicate.Value,
            WaitPropertyOperator.NotEquals => observed != predicate.Value,
            WaitPropertyOperator.Contains => Contains(observed, predicate.Value),
            _ => throw Invalid($"unknown property operator '{predicate.Operator}'"),
        };
    }

    private static bool Contains(ValueDto observed, ValueDto expected)
    {
        if (expected.Kind is not (ValueKind.String or ValueKind.Enum or ValueKind.Color))
        {
            throw Invalid("contains requires a string-like property value");
        }

        return observed.Text?.Contains(expected.Text ?? string.Empty, StringComparison.Ordinal) == true;
    }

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
        CancellationToken cancellationToken)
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
            if (WaitConditions.IsSatisfied(request, observed)) return WaitForResult.Success(observed);

            var elapsed = _clock.GetElapsedTime(started, _clock.GetTimestamp());
            if (elapsed >= timeout)
            {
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
