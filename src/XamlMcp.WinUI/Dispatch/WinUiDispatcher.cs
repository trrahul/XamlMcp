using Microsoft.UI.Dispatching;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;

namespace XamlMcp.WinUI.Dispatch;

/// <summary>Serializes agent operations through one WinUI DispatcherQueue.</summary>
public sealed class WinUiDispatcher
{
    /// <summary>Default per-call timeout.</summary>
    public static readonly TimeSpan DefaultTimeout = SerializedDispatchGate.DefaultTimeout;

    /// <summary>The priority used for every agent operation.</summary>
    public const DispatcherQueuePriority OperationPriority = DispatcherQueuePriority.Normal;

    private readonly DispatcherQueue _queue;
    private readonly SerializedDispatchGate _gate = new("WinUI");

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
    public Task<T> RunAsync<T>(
        Func<Task<T>> operation,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return _gate.RunAsync(
            operation,
            // TryEnqueue cannot abort an accepted operation, so the gate owns the
            // Pending/Entered/Abandoned handshake; here we only forward the entry callback.
            enter => _queue.TryEnqueue(OperationPriority, () => enter()),
            timeout,
            cancellationToken);
    }
}
