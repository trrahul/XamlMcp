namespace XamlMcp.Protocol;

/// <summary>The state a wait probe must observe before it can complete.</summary>
public enum WaitCondition
{
    /// <summary>The target has one unambiguous match.</summary>
    Exists,
    /// <summary>The target has no matches.</summary>
    NotExists,
    /// <summary>The target exists and is visible.</summary>
    Visible,
    /// <summary>The target exists and is enabled.</summary>
    Enabled,
    /// <summary>The target exists and has focus.</summary>
    Focused,
    /// <summary>The target property satisfies <see cref="WaitForRequest.Property"/>.</summary>
    Property,
}

/// <summary>Comparison operator for a property wait predicate.</summary>
public enum WaitPropertyOperator
{
    /// <summary>The property equals the requested value.</summary>
    Equals,
    /// <summary>The property differs from the requested value.</summary>
    NotEquals,
    /// <summary>The property display text contains the requested string-like value.</summary>
    Contains,
}

/// <summary>A property value comparison evaluated by <see cref="WaitCondition.Property"/>.</summary>
public sealed record WaitPropertyPredicateDto(
    string? Owner,
    string Name,
    WaitPropertyOperator Operator,
    ValueDto Value);

/// <summary>Request for a bounded, polling wait against a durable target.</summary>
public sealed record WaitForRequest
{
    /// <summary>Target locator or exact reference. A locator may have no current match.</summary>
    public TargetDto Target { get; init; } = new();

    /// <summary>The state to wait for.</summary>
    public WaitCondition Condition { get; init; }

    /// <summary>Required only for <see cref="WaitCondition.Property"/>.</summary>
    public WaitPropertyPredicateDto? Property { get; init; }

    /// <summary>Maximum wait time in milliseconds; the endpoint constrains it to 1..30,000.</summary>
    public int TimeoutMs { get; init; } = 5_000;

    /// <summary>Delay between probes in milliseconds; the endpoint constrains it to 10..1,000.</summary>
    public int PollIntervalMs { get; init; } = 50;
}

/// <summary>One coherent observation read during a wait probe.</summary>
public sealed record WaitObservedStateDto(
    bool Exists,
    NodeRef? Reference,
    bool? Visible,
    bool? Enabled,
    bool? Focused,
    ValueDto? PropertyValue,
    int TotalMatches,
    IReadOnlyList<TargetCandidateDto> Candidates);

/// <summary>Successful wait result; notExists carries a null reference.</summary>
public sealed record WaitForResult(
    bool Satisfied,
    NodeRef? Reference,
    WaitObservedStateDto Observed)
{
    /// <summary>Builds the successful result directly from the final probe state.</summary>
    public static WaitForResult Success(WaitObservedStateDto observed)
        => new(true, observed.Reference, observed);
}

/// <summary>Last observation returned with an outcome-indeterminate timeout.</summary>
public sealed record WaitTimeoutDetailsDto(
    int TimeoutMs,
    int PollCount,
    WaitObservedStateDto FinalObserved);
