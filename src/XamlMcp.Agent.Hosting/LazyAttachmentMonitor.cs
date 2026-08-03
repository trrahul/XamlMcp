namespace XamlMcp.Agent.Hosting;

/// <summary>Starts one attachment-owned monitor on first use and disposes it at most once.</summary>
public sealed class LazyAttachmentMonitor(Func<IDisposable> start) : IDisposable
{
    private readonly object _gate = new();
    private IDisposable? _subscription;
    private bool _disposed;

    /// <summary>Starts the monitor once unless this owner has already been disposed.</summary>
    public void EnsureStarted()
    {
        lock (_gate)
        {
            if (_disposed || _subscription is not null)
            {
                return;
            }

            _subscription = start();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        IDisposable? subscription;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            subscription = _subscription;
            _subscription = null;
        }

        subscription?.Dispose();
    }
}
