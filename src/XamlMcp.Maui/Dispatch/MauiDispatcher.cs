using Microsoft.Maui.Dispatching;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Maui.Dispatch;

/// <summary>Runs MAUI work on one dispatcher with bounded failure semantics.</summary>
public sealed class MauiDispatcher
{
    /// <summary>Default time allowed for one UI operation.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    private readonly IDispatcher _dispatcher;

    /// <summary>Creates a wrapper for the application's logical dispatcher.</summary>
    public MauiDispatcher(IDispatcher dispatcher)
        => _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

    /// <summary>Runs a callback inline or on the MAUI dispatcher.</summary>
    public async Task<T> RunAsync<T>(
        Func<T> callback,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(callback);
        cancellationToken.ThrowIfCancellationRequested();

        if (!_dispatcher.IsDispatchRequired)
        {
            return callback();
        }

        var effectiveTimeout = timeout ?? DefaultTimeout;
        if (effectiveTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout));
        }

        var completion = new TaskCompletionSource<T>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        const int pending = 0;
        const int entered = 1;
        const int abandoned = 2;
        var state = pending;
        var accepted = _dispatcher.Dispatch(() =>
        {
            if (Interlocked.CompareExchange(ref state, entered, pending) != pending)
            {
                return;
            }
            try
            {
                completion.TrySetResult(callback());
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
        });
        if (!accepted)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.AppUnresponsive,
                "The MAUI dispatcher refused the operation.");
        }

        var deadline = Task.Delay(effectiveTimeout, cancellationToken);
        var winner = await Task.WhenAny(completion.Task, deadline).ConfigureAwait(false);
        if (winner == completion.Task)
        {
            return await completion.Task.ConfigureAwait(false);
        }

        var stateAtDeadline = Interlocked.CompareExchange(ref state, abandoned, pending);
        cancellationToken.ThrowIfCancellationRequested();
        var code = stateAtDeadline == pending
            ? InspectorErrorCode.AppUnresponsive
            : InspectorErrorCode.OutcomeIndeterminate;
        throw new InspectorRpcException(
            code,
            code == InspectorErrorCode.AppUnresponsive
                ? "The MAUI dispatcher did not start the operation before the timeout."
                : "The MAUI operation exceeded the timeout after it started; its outcome is indeterminate.");
    }
}
