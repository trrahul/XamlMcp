using Avalonia.Threading;
using AvaloniaAiInspector.Protocol;
using AvaloniaAiInspector.Protocol.JsonRpc;

namespace AvaloniaAiInspector.Agent.Dispatch;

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
            var completed = await Task.WhenAny(task, Task.Delay(effectiveTimeout, cancellationToken))
                .ConfigureAwait(false);
            if (completed == task)
            {
                return await task.ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();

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

    /// <summary>Observes an abandoned operation task so its cancellation/fault is never unobserved.</summary>
    private static void Observe(Task task)
        => _ = task.ContinueWith(
            static t => _ = t.Exception,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}
