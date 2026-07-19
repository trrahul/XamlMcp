using Microsoft.UI.Dispatching;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.WinUI.Dispatch;

/// <summary>Serializes agent operations through one WinUI DispatcherQueue.</summary>
public sealed class WinUiDispatcher
{
    /// <summary>Default per-call timeout.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    /// <summary>The priority used for every agent operation.</summary>
    public const DispatcherQueuePriority OperationPriority = DispatcherQueuePriority.Normal;

    private readonly DispatcherQueue _queue;
    private readonly SemaphoreSlim _gate = new(1, 1);

    internal DispatcherQueue Queue => _queue;

    /// <summary>Creates a serialized wrapper over a live WinUI queue.</summary>
    public WinUiDispatcher(DispatcherQueue queue)
    {
        _queue = queue ?? throw new ArgumentNullException(nameof(queue));
    }

    /// <summary>Runs a synchronous operation on the attached WinUI queue.</summary>
    public Task<T> RunAsync<T>(
        Func<T> operation,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return RunAsync(() => Task.FromResult(operation()), timeout, cancellationToken);
    }

    /// <summary>Runs an asynchronous operation from the attached WinUI queue.</summary>
    public async Task<T> RunAsync<T>(
        Func<Task<T>> operation,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var effectiveTimeout = timeout ?? DefaultTimeout;
        if (effectiveTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must be positive.");
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        var releaseDeferred = false;
        var state = (int)EntryState.Pending;
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            if (!_queue.TryEnqueue(OperationPriority, () =>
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
                }))
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.AppUnresponsive,
                    "The WinUI DispatcherQueue rejected the operation; nothing was mutated.");
            }

            var timeoutTask = Task.Delay(effectiveTimeout);
            var cancellationSignal = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);
            using var cancellationRegistration = cancellationToken.Register(
                static state => ((TaskCompletionSource)state!).TrySetResult(),
                cancellationSignal);
            var winner = await Task.WhenAny(
                    completion.Task,
                    timeoutTask,
                    cancellationSignal.Task)
                .ConfigureAwait(false);

            if (winner == completion.Task)
            {
                return await completion.Task.ConfigureAwait(false);
            }

            if (Interlocked.CompareExchange(
                    ref state,
                    (int)EntryState.Abandoned,
                    (int)EntryState.Pending) == (int)EntryState.Pending)
            {
                if (winner == cancellationSignal.Task)
                {
                    throw new OperationCanceledException(cancellationToken);
                }

                throw new InspectorRpcException(
                    InspectorErrorCode.AppUnresponsive,
                    $"The WinUI operation did not enter the queue within {effectiveTimeout.TotalMilliseconds:0} ms; nothing was mutated.");
            }

            if (completion.Task.IsCompleted)
            {
                return await completion.Task.ConfigureAwait(false);
            }

            releaseDeferred = true;
            ObserveAndRelease(completion.Task);
            if (winner == cancellationSignal.Task)
            {
                throw new OperationCanceledException(cancellationToken);
            }

            throw new InspectorRpcException(
                InspectorErrorCode.OutcomeIndeterminate,
                $"The WinUI operation started but did not finish within {effectiveTimeout.TotalMilliseconds:0} ms; it may still complete - re-query before trusting state.");
        }
        finally
        {
            if (!releaseDeferred)
            {
                _gate.Release();
            }
        }
    }

    private static async Task ExecuteAsync<T>(
        Func<Task<T>> operation,
        TaskCompletionSource<T> completion)
    {
        try
        {
            completion.TrySetResult(await operation());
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

    private void ObserveAndRelease(Task task)
        => _ = task.ContinueWith(
            completed =>
            {
                _ = completed.Exception;
                _gate.Release();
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
