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
    private readonly Action? _beforeAbandon;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Creates a gate whose timeout messages name <paramref name="frameworkName"/>.</summary>
    public SerializedDispatchGate(string frameworkName)
        : this(frameworkName, static (timeout, token) => Task.Delay(timeout, token))
    {
    }

    // Test seams: the delay drives timeouts without a wall clock; beforeAbandon controls an entry
    // that completes after a timeout wins but before the non-abortable overload classifies it.
    internal SerializedDispatchGate(
        string frameworkName,
        Func<TimeSpan, CancellationToken, Task> delay,
        Action? beforeAbandon = null)
    {
        _frameworkName = frameworkName ?? throw new ArgumentNullException(nameof(frameworkName));
        _delay = delay ?? throw new ArgumentNullException(nameof(delay));
        _beforeAbandon = beforeAbandon;
    }

    /// <summary>
    /// Runs an operation whose enqueue yields an abortable handle: a task for the operation's
    /// completion plus a <c>TryAbort</c> returning <see langword="true"/> when the operation was
    /// still queued (never started) and <see langword="false"/> when it had already begun. Avalonia
    /// and WPF <c>DispatcherOperation</c> map onto this shape.
    /// </summary>
    public async Task<T> RunAsync<T>(
        Func<(Task<T> Task, Func<bool> TryAbort)> enqueue,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(enqueue);
        var effectiveTimeout = ResolveTimeout(timeout);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        var releaseDeferred = false;
        try
        {
            var (task, tryAbort) = enqueue();

            // Linked so the fast path (task wins) can cancel the delay immediately instead of
            // leaving a timer alive for the rest of effectiveTimeout.
            using var delayCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var completed = await Task.WhenAny(task, _delay(effectiveTimeout, delayCancellation.Token))
                .ConfigureAwait(false);
            if (completed == task)
            {
                delayCancellation.Cancel();
                return await task.ConfigureAwait(false);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                // The caller (not the timeout) cancelled mid-wait. Abort and observe the queued
                // operation before throwing, or it can run later unseen and mutate state with an
                // unobserved exception.
                releaseDeferred = !tryAbort();
                ObserveAndRelease(task, releaseDeferred);
                throw new OperationCanceledException(cancellationToken);
            }

            // TryAbort() true means the operation never left the queue; false means it already
            // started running, so the gate is not released here - it follows the abandoned operation
            // to completion instead of letting the next request interleave with its UI work.
            var aborted = tryAbort();
            if (!aborted && task.IsCompleted)
            {
                return await task.ConfigureAwait(false);
            }

            releaseDeferred = !aborted;
            ObserveAndRelease(task, releaseDeferred);
            throw TimeoutFailure(effectiveTimeout, neverStarted: aborted);
        }
        finally
        {
            if (!releaseDeferred)
            {
                _gate.Release();
            }
        }
    }

    /// <summary>
    /// Runs an operation entered through a fire-and-forget enqueue that cannot be aborted once
    /// accepted (WinUI <c>DispatcherQueue.TryEnqueue</c>, MAUI <c>IDispatcher.Dispatch</c>). The gate
    /// owns the Pending/Entered/Abandoned handshake that decides never-started vs
    /// started-but-unfinished, including the recheck that returns the result of an operation that
    /// finished in the instant the timeout fired.
    /// </summary>
    public async Task<T> RunAsync<T>(
        Func<Task<T>> operation,
        Func<Action, bool> tryEnqueue,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(tryEnqueue);
        var effectiveTimeout = ResolveTimeout(timeout);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        var releaseDeferred = false;
        var state = (int)EntryState.Pending;
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            void Enter()
            {
                if (Interlocked.CompareExchange(
                        ref state,
                        (int)EntryState.Entered,
                        (int)EntryState.Pending) != (int)EntryState.Pending)
                {
                    completion.TrySetCanceled();
                    return;
                }

                _ = ExecuteAsync(operation, completion);
            }

            if (!tryEnqueue(Enter))
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.AppUnresponsive,
                    $"The {_frameworkName} dispatcher rejected the operation; nothing was mutated.");
            }

            using var delayCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var winner = await Task.WhenAny(completion.Task, _delay(effectiveTimeout, delayCancellation.Token))
                .ConfigureAwait(false);
            if (winner == completion.Task)
            {
                delayCancellation.Cancel();
                return await completion.Task.ConfigureAwait(false);
            }

            _beforeAbandon?.Invoke();
            if (Interlocked.CompareExchange(
                    ref state,
                    (int)EntryState.Abandoned,
                    (int)EntryState.Pending) == (int)EntryState.Pending)
            {
                // The operation never entered. Caller cancellation is classified before the timeout,
                // so a call the caller aborted reports cancellation rather than AppUnresponsive.
                if (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }

                throw TimeoutFailure(effectiveTimeout, neverStarted: true);
            }

            // The operation had already entered. If it finished in the instant the timeout fired,
            // return its result rather than a spurious indeterminate outcome.
            if (completion.Task.IsCompleted)
            {
                return await completion.Task.ConfigureAwait(false);
            }

            // Started but unfinished: the gate follows the abandoned operation to completion -
            // releasing it here would let the next request interleave with the zombie's UI work.
            releaseDeferred = true;
            ObserveAndRelease(completion.Task, releaseGate: true);
            if (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }

            throw TimeoutFailure(effectiveTimeout, neverStarted: false);
        }
        finally
        {
            if (!releaseDeferred)
            {
                _gate.Release();
            }
        }
    }

    private TimeSpan ResolveTimeout(TimeSpan? timeout)
    {
        var effectiveTimeout = timeout ?? DefaultTimeout;
        if (effectiveTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must be positive.");
        }

        return effectiveTimeout;
    }

    private InspectorRpcException TimeoutFailure(TimeSpan timeout, bool neverStarted)
        => neverStarted
            ? new InspectorRpcException(
                InspectorErrorCode.AppUnresponsive,
                $"The {_frameworkName} dispatcher did not start the operation within {timeout.TotalMilliseconds:0} ms; nothing was mutated.")
            : new InspectorRpcException(
                InspectorErrorCode.OutcomeIndeterminate,
                $"The {_frameworkName} operation started but did not finish within {timeout.TotalMilliseconds:0} ms; it may still complete - re-query before trusting state.");

    private static async Task ExecuteAsync<T>(Func<Task<T>> operation, TaskCompletionSource<T> completion)
    {
        try
        {
            // ConfigureAwait(false) only moves the TrySetResult continuation off the UI context;
            // the operation body itself still starts on the dispatcher thread and its own awaits
            // capture the UI context as before.
            completion.TrySetResult(await operation().ConfigureAwait(false));
        }
        catch (OperationCanceledException exception)
        {
            completion.TrySetCanceled(exception.CancellationToken);
        }
        catch (Exception exception)
        {
            completion.TrySetException(exception);
        }
    }

    private void ObserveAndRelease(Task task, bool releaseGate)
        => _ = task.ContinueWith(
            completed =>
            {
                _ = completed.Exception;
                if (releaseGate)
                {
                    _gate.Release();
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

    private enum EntryState
    {
        Pending,
        Entered,
        Abandoned,
    }
}
