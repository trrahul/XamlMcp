namespace XamlMcp.Agent.Hosting;

/// <summary>
/// Retains a scalar value directly or an object value weakly so framework metadata can detect
/// semantic rebinding without extending the value's lifetime.
/// </summary>
public sealed class WeakValueIdentity
{
    private readonly object? _scalar;
    private readonly WeakReference<object>? _reference;

    private WeakValueIdentity(object? scalar, WeakReference<object>? reference)
    {
        _scalar = scalar;
        _reference = reference;
    }

    /// <summary>Captures a value without strongly retaining reference-type instances.</summary>
    public static WeakValueIdentity Capture(object? value)
        => value is null or string || value?.GetType().IsValueType == true
            ? new WeakValueIdentity(value, null)
            : new WeakValueIdentity(null, new WeakReference<object>(value!));

    /// <summary>Returns whether the current value has the captured scalar or object identity.</summary>
    public bool Matches(object? value)
        => _reference is not null
            ? _reference.TryGetTarget(out var recorded) && ReferenceEquals(recorded, value)
            : Equals(_scalar, value);
}
