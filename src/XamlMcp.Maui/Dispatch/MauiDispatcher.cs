using Microsoft.Maui.Dispatching;
using XamlMcp.Agent.Hosting;
using XamlMcp.Maui.Platform;
using XamlMcp.Protocol;

namespace XamlMcp.Maui.Dispatch;

/// <summary>Runs MAUI work on one dispatcher with bounded failure semantics.</summary>
public sealed class MauiDispatcher : IMauiPlatformDispatcher
{
    /// <summary>Default time allowed for one UI operation.</summary>
    public static readonly TimeSpan DefaultTimeout = SerializedDispatchGate.DefaultTimeout;

    private readonly IDispatcher _dispatcher;
    private readonly SerializedDispatchGate _gate = new("MAUI");

    /// <summary>Creates a wrapper for the application's logical dispatcher.</summary>
    public MauiDispatcher(IDispatcher dispatcher)
        => _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

    /// <summary>Runs a callback inline or on the MAUI dispatcher.</summary>
    public Task<T> RunAsync<T>(
        Func<T> callback,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return RunAsync(_ => Task.FromResult(callback()), timeout, cancellationToken);
    }

    /// <inheritdoc />
    public Task<T> RunAsync<T>(
        Func<CancellationToken, Task<T>> callback,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return _gate.RunAsync(
            () => callback(cancellationToken),
            // MAUI cannot abort an accepted operation, so the gate owns the
            // Pending/Entered/Abandoned handshake; the entry runs inline when already on the
            // dispatcher thread, otherwise it is posted.
            enter =>
            {
                if (_dispatcher.IsDispatchRequired)
                {
                    return _dispatcher.Dispatch(enter);
                }

                enter();
                return true;
            },
            timeout,
            cancellationToken);
    }
}
