using Microsoft.UI.Dispatching;

namespace XamlMcp.WinUI;

/// <summary>Creates the process-scoped development inspector session for a WinUI application.</summary>
public static class WinUiXamlMcp
{
    private static readonly object s_gate = new();
    private static WinUiXamlMcpSession? s_current;

    /// <summary>
    /// Attaches the inspector to the current UI thread. Keep the call inside the consumer's DEBUG
    /// compilation block, then explicitly register every Window created by the application.
    /// </summary>
    public static WinUiXamlMcpSession Attach()
    {
        var queue = DispatcherQueue.GetForCurrentThread()
            ?? throw new InvalidOperationException(
                "WinUiXamlMcp.Attach must run on an initialized WinUI DispatcherQueue.");
        if (SynchronizationContext.Current is null)
        {
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherQueueSynchronizationContext(queue));
        }
        else if (SynchronizationContext.Current is not DispatcherQueueSynchronizationContext)
        {
            throw new InvalidOperationException(
                "WinUiXamlMcp.Attach requires a DispatcherQueueSynchronizationContext; "
                + "the current custom SynchronizationContext was left unchanged.");
        }

        lock (s_gate)
        {
            if (s_current is { } current)
            {
                if (current.IsDisposed)
                {
                    throw new InvalidOperationException(
                        "The previous WinUI inspector session disposal is still in progress.");
                }
                if (!ReferenceEquals(current.DispatcherQueue, queue))
                {
                    throw new InvalidOperationException(
                        "The process already has a WinUI inspector session on another DispatcherQueue.");
                }

                return current;
            }

            WinUiXamlMcpSession? created = null;
            created = new WinUiXamlMcpSession(
                queue,
                endpoint: null,
                options: null,
                onDisposed: () => Clear(created!));
            s_current = created;
            return created;
        }
    }

    private static void Clear(WinUiXamlMcpSession session)
    {
        lock (s_gate)
        {
            if (ReferenceEquals(s_current, session))
            {
                s_current = null;
            }
        }
    }
}
