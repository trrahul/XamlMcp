using Avalonia.Threading;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Dispatch;

/// <summary>Serialized UI-thread dispatch, one operation in flight at a time, later requests queue behind it.</summary>
public sealed class UiDispatcher
{
    /// <summary>Default per-call timeout.</summary>
    public static readonly TimeSpan DefaultTimeout = SerializedDispatchGate.DefaultTimeout;

    private readonly SerializedDispatchGate _gate = new("Avalonia");

    /// <summary>Runs <paramref name="operation"/> on the UI thread and returns its result.</summary>
    /// <exception cref="InspectorRpcException">AppUnresponsive if the operation never started; OutcomeIndeterminate if it timed out mid-run.</exception>
    public Task<T> RunAsync<T>(
        Func<T> operation, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        // Delegate to the async overload so the gate/abort/timeout logic lives in one place; the
        // null check stays synchronous to match the previous throw-before-await behavior.
        return RunAsync(() => Task.FromResult(operation()), timeout, cancellationToken);
    }

    /// <summary>Runs an async operation on the UI thread without blocking it, same as the sync overload.</summary>
    /// <exception cref="InspectorRpcException">AppUnresponsive if the operation never started; OutcomeIndeterminate if it timed out mid-run.</exception>
    public Task<T> RunAsync<T>(
        Func<Task<T>> operation, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return _gate.RunAsync(
            () =>
            {
                // Explicit type argument selects InvokeAsync<TResult>(Func<TResult>) with TResult =
                // Task<T> - the returned DispatcherOperation is abortable while queued (the Func<Task>
                // overloads are not), and Abort() reports whether it never left the queue.
                var dispatched = Dispatcher.UIThread.InvokeAsync<Task<T>>(() => operation());
                return (dispatched.GetTask().Unwrap(), (Func<bool>)dispatched.Abort);
            },
            timeout,
            cancellationToken);
    }
}
