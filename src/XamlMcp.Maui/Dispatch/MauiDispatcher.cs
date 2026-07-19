using Microsoft.Maui.Dispatching;
using XamlMcp.Maui.Platform;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Maui.Dispatch;

/// <summary>Runs MAUI work on one dispatcher with bounded failure semantics.</summary>
public sealed class MauiDispatcher : IMauiPlatformDispatcher
{
    /// <summary>Default time allowed for one UI operation.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    private readonly IDispatcher _dispatcher;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Creates a wrapper for the application's logical dispatcher.</summary>
    public MauiDispatcher(IDispatcher dispatcher)
        => _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

    /// <summary>Runs a callback inline or on the MAUI dispatcher.</summary>
    public async Task<T> RunAsync<T>(
        Func<T> callback,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
        => await RunAsync(
            _ => Task.FromResult(callback()),
            timeout,
            cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<T> RunAsync<T>(
        Func<CancellationToken, Task<T>> callback,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(callback);
        cancellationToken.ThrowIfCancellationRequested();
        var effectiveTimeout = timeout ?? DefaultTimeout;
        if (effectiveTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout));
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        var releaseGate = true;
        try
        {
            var completion = new TaskCompletionSource<T>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            const int pending = 0;
            const int entered = 1;
            const int abandoned = 2;
            var state = pending;

            void Enter()
            {
                if (Interlocked.CompareExchange(ref state, entered, pending) != pending)
                {
                    return;
                }
                _ = ExecuteAsync();
            }

            async Task ExecuteAsync()
            {
                try
                {
                    // Preserve the MAUI UI synchronization context across asynchronous observation work.
                    completion.TrySetResult(await callback(cancellationToken));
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

            void HoldGateUntilCompletion()
            {
                releaseGate = false;
                _ = completion.Task.ContinueWith(
                    static (_, state) => ((SemaphoreSlim)state!).Release(),
                    _gate,
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }

            if (_dispatcher.IsDispatchRequired)
            {
                if (!_dispatcher.Dispatch(Enter))
                {
                    throw new InspectorRpcException(
                        InspectorErrorCode.AppUnresponsive,
                        "The MAUI dispatcher refused the operation.");
                }
            }
            else
            {
                Enter();
            }

            var deadline = Task.Delay(effectiveTimeout, cancellationToken);
            var winner = await Task.WhenAny(completion.Task, deadline).ConfigureAwait(false);
            if (winner == completion.Task)
            {
                return await completion.Task.ConfigureAwait(false);
            }

            var stateAtDeadline = Interlocked.CompareExchange(ref state, abandoned, pending);
            if (cancellationToken.IsCancellationRequested && stateAtDeadline != pending)
            {
                HoldGateUntilCompletion();
            }
            cancellationToken.ThrowIfCancellationRequested();
            var code = stateAtDeadline == pending
                ? InspectorErrorCode.AppUnresponsive
                : InspectorErrorCode.OutcomeIndeterminate;
            if (code == InspectorErrorCode.OutcomeIndeterminate)
            {
                HoldGateUntilCompletion();
            }
            throw new InspectorRpcException(
                code,
                code == InspectorErrorCode.AppUnresponsive
                    ? "The MAUI dispatcher did not start the operation before the timeout."
                    : "The MAUI operation exceeded the timeout after it started; its outcome is indeterminate.");
        }
        finally
        {
            if (releaseGate)
            {
                _gate.Release();
            }
        }
    }
}
