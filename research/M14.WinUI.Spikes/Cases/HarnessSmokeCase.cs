namespace M14.WinUI.Spikes.Cases;

internal sealed class HarnessSmokeCase : ISpikeCase
{
    public string Id => "harness-smoke";

    public Task RunAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var dispatcherQueue = context.Window.DispatcherQueue;
        SpikeAssert.True(dispatcherQueue is not null, "Window DispatcherQueue is null.");
        SpikeAssert.True(dispatcherQueue!.HasThreadAccess, "Case is not running on the window thread.");
        SpikeAssert.True(context.Root.XamlRoot is not null, "Activated root has no XamlRoot.");
        return Task.CompletedTask;
    }
}
