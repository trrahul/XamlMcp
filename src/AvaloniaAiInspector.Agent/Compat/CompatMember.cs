namespace AvaloniaAiInspector.Agent.Compat;

/// <summary>Non-generic view of a shim member, for capability aggregation.</summary>
public interface ICompatMember
{
    /// <summary>Diagnostic name of the member (stable, used in capability reports).</summary>
    string Name { get; }

    /// <summary>True when the delegate resolved against the loaded Avalonia.</summary>
    bool IsResolved { get; }

    /// <summary>Why resolution failed; null when resolved.</summary>
    string? FailureReason { get; }
}

/// <summary>
/// One Tier-S shim member (design §3.1/§5.3): either a resolved delegate or a failure reason.
/// Resolution never throws — failures become capability flags; only calling an unresolved
/// member's <see cref="Require"/> throws.
/// </summary>
/// <typeparam name="T">The delegate type of the shim member.</typeparam>
public sealed class CompatMember<T> : ICompatMember where T : class
{
    private readonly T? _value;

    private CompatMember(string name, T? value, string? failureReason)
    {
        Name = name;
        _value = value;
        FailureReason = failureReason;
    }

    /// <summary>Diagnostic name of the member (stable, used in capability reports).</summary>
    public string Name { get; }

    /// <summary>True when the delegate resolved against the loaded Avalonia.</summary>
    public bool IsResolved => _value is not null;

    /// <summary>Why resolution failed; null when resolved.</summary>
    public string? FailureReason { get; }

    /// <summary>The resolved delegate, or null.</summary>
    public T? OrNull() => _value;

    /// <summary>The resolved delegate; throws naming the member and reason when unresolved.</summary>
    public T Require()
        => _value ?? throw new InvalidOperationException(
            $"Compat member '{Name}' is unavailable on this Avalonia version: {FailureReason}");

    /// <summary>Creates a resolved member.</summary>
    public static CompatMember<T> Resolved(string name, T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(name, value, null);
    }

    /// <summary>Creates a failed member with a human-readable reason.</summary>
    public static CompatMember<T> Failed(string name, string reason) => new(name, null, reason);

    /// <summary>Runs <paramref name="factory"/>, capturing any exception as the failure reason.</summary>
    public static CompatMember<T> Probe(string name, Func<T> factory)
    {
        try
        {
            return Resolved(name, factory());
        }
        catch (Exception ex)
        {
            return Failed(name, $"{ex.GetType().Name}: {ex.Message}");
        }
    }
}
