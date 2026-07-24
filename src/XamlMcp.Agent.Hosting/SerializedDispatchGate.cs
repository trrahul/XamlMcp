using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Agent.Hosting;

/// <summary>
/// The serialized UI-thread dispatch gate shared by every framework agent: one operation runs at a
/// time and later requests queue behind it, with a per-call timeout that classifies a stalled
/// operation as never-started (<see cref="InspectorErrorCode.AppUnresponsive"/>) or
/// started-but-unfinished (<see cref="InspectorErrorCode.OutcomeIndeterminate"/>) and holds the gate
/// closed behind an abandoned operation until it actually completes.
/// </summary>
public sealed class SerializedDispatchGate
{
    /// <summary>Default per-call timeout.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    private readonly string _frameworkName;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    /// <summary>Creates a gate whose timeout messages name <paramref name="frameworkName"/>.</summary>
    public SerializedDispatchGate(string frameworkName)
        : this(frameworkName, static (timeout, token) => Task.Delay(timeout, token))
    {
    }

    // Test seam: injecting the delay lets unit tests drive the timeout deterministically instead of
    // racing a wall-clock Task.Delay.
    internal SerializedDispatchGate(string frameworkName, Func<TimeSpan, CancellationToken, Task> delay)
    {
        _frameworkName = frameworkName ?? throw new ArgumentNullException(nameof(frameworkName));
        _delay = delay ?? throw new ArgumentNullException(nameof(delay));
    }

    /// <summary>
    /// Runs an operation whose enqueue yields an abortable handle: a task for the operation's
    /// completion plus a <c>TryAbort</c> returning <see langword="true"/> when the operation was
    /// still queued (never started) and <see langword="false"/> when it had already begun. Avalonia
    /// and WPF <c>DispatcherOperation</c> map onto this shape.
    /// </summary>
    public Task<T> RunAsync<T>(
        Func<(Task<T> Task, Func<bool> TryAbort)> enqueue,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
        => throw new NotImplementedException();

    /// <summary>
    /// Runs an operation entered through a fire-and-forget enqueue that cannot be aborted once
    /// accepted (WinUI <c>DispatcherQueue.TryEnqueue</c>, MAUI <c>IDispatcher.Dispatch</c>).
    /// </summary>
    public Task<T> RunAsync<T>(
        Func<Task<T>> operation,
        Func<Action, bool> tryEnqueue,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
        => throw new NotImplementedException();
}
