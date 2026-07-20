namespace XamlMcp.Maui.Platforms.Android;

internal sealed class AndroidAgentServerTeardown(
    Action cancelStopping,
    Action stopListener,
    Action disposeActiveClient,
    Action disposeDescriptor,
    Action signalStop) : IDisposable
{
    private int _disposed;

    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) { return; }

        var failures = new List<Exception>();
        try
        {
            Attempt(cancelStopping, failures);
            Attempt(stopListener, failures);
            Attempt(disposeActiveClient, failures);
            Attempt(disposeDescriptor, failures);
        }
        finally
        {
            Attempt(signalStop, failures);
        }

        if (failures.Count > 0)
        {
            throw new AggregateException(
                $"One or more Android agent teardown operations failed ({failures.Count}).",
                failures);
        }
    }

    private static void Attempt(Action operation, ICollection<Exception> failures)
    {
        try { operation(); }
        catch
        {
            failures.Add(new InvalidOperationException(
                "Android agent teardown operation failed."));
        }
    }
}
