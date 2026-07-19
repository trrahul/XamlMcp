using System.Windows.Threading;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Wpf.Dispatch;

/// <summary>Serializes agent operations through one WPF application dispatcher.</summary>
public sealed class WpfDispatcher
{
    /// <summary>Default per-call timeout.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    /// <summary>The named priority used for every agent operation.</summary>
    public const DispatcherPriority OperationPriority = DispatcherPriority.Normal;

    private readonly Dispatcher _dispatcher;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Creates a serialized wrapper over the attachment dispatcher's queue.</summary>
    public WpfDispatcher(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    /// <summary>Runs a synchronous operation on the attached WPF dispatcher.</summary>
    /// <exception cref="InspectorRpcException">Queued timeout or started-but-incomplete timeout.</exception>
    public async Task<T> RunAsync<T>(
        Func<T> operation,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var effectiveTimeout = timeout ?? DefaultTimeout;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        var releaseDeferred = false;
        try
        {
            var dispatched = _dispatcher.InvokeAsync(operation, OperationPriority);
            var task = dispatched.Task;
            using var delayCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var completed = await Task.WhenAny(
                    task,
                    Task.Delay(effectiveTimeout, delayCancellation.Token))
                .ConfigureAwait(false);
            if (completed == task)
            {
                delayCancellation.Cancel();
                return await task.ConfigureAwait(false);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                releaseDeferred = !dispatched.Abort();
                ObserveAndRelease(task, releaseDeferred);
                throw new OperationCanceledException(cancellationToken);
            }

            var aborted = dispatched.Abort();
            releaseDeferred = !aborted;
            ObserveAndRelease(task, releaseDeferred);
            throw TimeoutException(effectiveTimeout, aborted);
        }
        finally
        {
            if (!releaseDeferred)
            {
                _gate.Release();
            }
        }
    }

    /// <summary>Runs an asynchronous operation from the attached WPF dispatcher.</summary>
    /// <exception cref="InspectorRpcException">Queued timeout or started-but-incomplete timeout.</exception>
    public async Task<T> RunAsync<T>(
        Func<Task<T>> operation,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var effectiveTimeout = timeout ?? DefaultTimeout;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        var releaseDeferred = false;
        try
        {
            var dispatched = _dispatcher.InvokeAsync(operation, OperationPriority);
            var task = dispatched.Task.Unwrap();
            using var delayCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var completed = await Task.WhenAny(
                    task,
                    Task.Delay(effectiveTimeout, delayCancellation.Token))
                .ConfigureAwait(false);
            if (completed == task)
            {
                delayCancellation.Cancel();
                return await task.ConfigureAwait(false);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                releaseDeferred = !dispatched.Abort();
                ObserveAndRelease(task, releaseDeferred);
                throw new OperationCanceledException(cancellationToken);
            }

            var aborted = dispatched.Abort();
            releaseDeferred = !aborted;
            ObserveAndRelease(task, releaseDeferred);
            throw TimeoutException(effectiveTimeout, aborted);
        }
        finally
        {
            if (!releaseDeferred)
            {
                _gate.Release();
            }
        }
    }

    private static InspectorRpcException TimeoutException(TimeSpan timeout, bool aborted)
        => aborted
            ? new InspectorRpcException(
                InspectorErrorCode.AppUnresponsive,
                $"The WPF dispatcher did not accept the operation within {timeout.TotalMilliseconds:0} ms; nothing was mutated.")
            : new InspectorRpcException(
                InspectorErrorCode.OutcomeIndeterminate,
                $"The WPF operation started but did not finish within {timeout.TotalMilliseconds:0} ms; it may still complete - re-query before trusting state.");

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
}
