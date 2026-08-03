using System.Windows.Threading;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Wpf.Dispatch;

/// <summary>Serializes agent operations through one WPF application dispatcher.</summary>
public sealed class WpfDispatcher
{
    /// <summary>Default per-call timeout.</summary>
    public static readonly TimeSpan DefaultTimeout = SerializedDispatchGate.DefaultTimeout;

    /// <summary>The named priority used for every agent operation.</summary>
    public const DispatcherPriority OperationPriority = DispatcherPriority.Normal;

    private readonly Dispatcher _dispatcher;
    private readonly SerializedDispatchGate _gate = new("WPF");

    /// <summary>Creates a serialized wrapper over the attachment dispatcher's queue.</summary>
    public WpfDispatcher(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    internal Dispatcher NativeDispatcher => _dispatcher;

    /// <summary>Runs a synchronous operation on the attached WPF dispatcher.</summary>
    /// <exception cref="InspectorRpcException">Queued timeout or started-but-incomplete timeout.</exception>
    public Task<T> RunAsync<T>(
        Func<T> operation,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return RunAsync(() => Task.FromResult(operation()), timeout, cancellationToken);
    }

    /// <summary>Runs an asynchronous operation from the attached WPF dispatcher.</summary>
    /// <exception cref="InspectorRpcException">Queued timeout or started-but-incomplete timeout.</exception>
    public Task<T> RunAsync<T>(
        Func<Task<T>> operation,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return _gate.RunAsync(
            () =>
            {
                // The DispatcherOperation is abortable while queued; Abort() reports whether it
                // never left the queue (true) or had already started running (false).
                var dispatched = _dispatcher.InvokeAsync(operation, OperationPriority);
                return (dispatched.Task.Unwrap(), (Func<bool>)dispatched.Abort);
            },
            timeout,
            cancellationToken);
    }
}
