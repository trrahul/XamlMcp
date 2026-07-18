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
        var releaseDeferred = false;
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
                releaseDeferred = !dispatched.Abort();
                ObserveAndRelease(task, releaseDeferred);
                throw new OperationCanceledException(cancellationToken);
            }

            // Abort() returning true means the operation never left the dispatcher queue
            // (its task transitions to Canceled); false means it already started running - in
            // which case the gate is NOT released here: the abandoned operation is still doing
            // UI work (§4 one-in-flight would break, and §8.5 digests would interleave), so
            // the gate follows it to completion instead.
            var aborted = dispatched.Abort();
            releaseDeferred = !aborted;
            ObserveAndRelease(task, releaseDeferred);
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
            if (!releaseDeferred)
            {
                _gate.Release();
            }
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
        var releaseDeferred = false;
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
                releaseDeferred = !dispatched.Abort();
                ObserveAndRelease(task, releaseDeferred);
                throw new OperationCanceledException(cancellationToken);
            }

            // Started-but-unfinished (typically mid-settle §8.5): the gate follows the abandoned
            // operation to completion - releasing it here would let the next RPC interleave
            // with the zombie's remaining UI work and corrupt both observations.
            var aborted = dispatched.Abort();
            releaseDeferred = !aborted;
            ObserveAndRelease(task, releaseDeferred);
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
            if (!releaseDeferred)
            {
                _gate.Release();
            }
        }
    }

    /// <summary>Observes an abandoned operation task (its cancellation/fault must never go
    /// unobserved) and, when the caller deferred it, releases the serialization gate once the
    /// abandoned operation actually finishes.</summary>
    private void ObserveAndRelease(Task task, bool releaseGate)
        => _ = task.ContinueWith(
            t =>
            {
                _ = t.Exception;
                if (releaseGate)
                {
                    _gate.Release();
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}
