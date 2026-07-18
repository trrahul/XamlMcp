using Avalonia.Threading;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Dispatch;

/// <summary>
/// Serialized UI-thread dispatch (design §4): one UI-touching operation in flight at a time;
/// later requests queue behind it. On timeout the queued operation is aborted —
/// <c>app-unresponsive</c> when the abort succeeded (nothing ran, nothing mutated),
/// <c>outcome-indeterminate</c> when the operation had already started (the mutation may still
/// apply; the caller must re-query before trusting any state). No fire-and-forget: abandoned
/// operation tasks are always observed.
/// </summary>
public sealed class UiDispatcher
{
    /// <summary>Default per-call timeout (design §4).</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Runs <paramref name="operation"/> on the UI thread and returns its result.</summary>
    /// <exception cref="InspectorRpcException">
    /// <see cref="InspectorErrorCode.AppUnresponsive"/> when the operation never started within
    /// the timeout; <see cref="InspectorErrorCode.OutcomeIndeterminate"/> when it started but
    /// did not finish in time. Exceptions thrown by the operation itself propagate unchanged.
    /// </exception>
    public async Task<T> RunAsync<T>(
        Func<T> operation, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var effectiveTimeout = timeout ?? DefaultTimeout;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var dispatched = Dispatcher.UIThread.InvokeAsync(operation);
            var task = dispatched.GetTask();

            // Linked so the fast path (task wins) can cancel the delay immediately instead of
            // leaving a Task.Delay timer alive for the rest of effectiveTimeout.
            using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var completed = await Task.WhenAny(task, Task.Delay(effectiveTimeout, delayCts.Token))
                .ConfigureAwait(false);
            if (completed == task)
            {
                delayCts.Cancel();
                return await task.ConfigureAwait(false);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                // The caller (not the timeout) cancelled mid-wait. Abort and observe the queued
                // operation before throwing - otherwise it can run later with nobody waiting on
                // it, mutating state unseen and turning any fault into an unobserved exception.
                dispatched.Abort();
                Observe(task);
                throw new OperationCanceledException(cancellationToken);
            }

            // Abort() returning true means the operation never left the dispatcher queue
            // (its task transitions to Canceled); false means it already started running.
            var aborted = dispatched.Abort();
            Observe(task);
            throw aborted
                ? new InspectorRpcException(
                    InspectorErrorCode.AppUnresponsive,
                    $"The UI thread did not accept the operation within {effectiveTimeout.TotalMilliseconds:0} ms; nothing was mutated.")
                : new InspectorRpcException(
                    InspectorErrorCode.OutcomeIndeterminate,
                    $"The operation started but did not finish within {effectiveTimeout.TotalMilliseconds:0} ms; it may still complete - re-query before trusting any state.");
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Runs an async <paramref name="operation"/> on the UI thread (it may await —
    /// e.g. the §8.5 settle window — without blocking that thread) and returns its result.
    /// Same serialization gate and error taxonomy as the sync overload: once the operation's
    /// synchronous head has started, a timeout is <c>outcome-indeterminate</c> — the mutation
    /// may already be applied.</summary>
    /// <exception cref="InspectorRpcException">
    /// <see cref="InspectorErrorCode.AppUnresponsive"/> when the operation never started within
    /// the timeout; <see cref="InspectorErrorCode.OutcomeIndeterminate"/> when it started but
    /// did not finish in time. Exceptions thrown by the operation itself propagate unchanged.
    /// </exception>
    public async Task<T> RunAsync<T>(
        Func<Task<T>> operation, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var effectiveTimeout = timeout ?? DefaultTimeout;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Explicit type argument selects InvokeAsync<TResult>(Func<TResult>) with
            // TResult = Task<T>: the returned DispatcherOperation is abortable while queued,
            // which the Func<Task> overloads (plain Task, no Abort) are not.
            var dispatched = Dispatcher.UIThread.InvokeAsync<Task<T>>(() => operation());
            var task = dispatched.GetTask().Unwrap();

            using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var completed = await Task.WhenAny(task, Task.Delay(effectiveTimeout, delayCts.Token))
                .ConfigureAwait(false);
            if (completed == task)
            {
                delayCts.Cancel();
                return await task.ConfigureAwait(false);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                dispatched.Abort();
                Observe(task);
                throw new OperationCanceledException(cancellationToken);
            }

            var aborted = dispatched.Abort();
            Observe(task);
            throw aborted
                ? new InspectorRpcException(
                    InspectorErrorCode.AppUnresponsive,
                    $"The UI thread did not accept the operation within {effectiveTimeout.TotalMilliseconds:0} ms; nothing was mutated.")
                : new InspectorRpcException(
                    InspectorErrorCode.OutcomeIndeterminate,
                    $"The operation started but did not finish within {effectiveTimeout.TotalMilliseconds:0} ms; it may still complete - re-query before trusting any state.");
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Observes an abandoned operation task so its cancellation/fault is never unobserved.</summary>
    private static void Observe(Task task)
        => _ = task.ContinueWith(
            static t => _ = t.Exception,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}
