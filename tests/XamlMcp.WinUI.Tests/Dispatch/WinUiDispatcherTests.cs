using Microsoft.UI.Dispatching;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Dispatch;
using Xunit;

namespace XamlMcp.WinUI.Tests.Dispatch;

public sealed class WinUiDispatcherTests
{
    private static WinUiDispatcherFixture Fixture => WinUiDispatcherFixture.Shared;

    [Fact]
    public async Task RunAsync_Should_Execute_On_The_Owning_DispatcherQueue()
    {
        var dispatcher = new WinUiDispatcher(Fixture.Window.DispatcherQueue);

        var hasThreadAccess = await dispatcher.RunAsync(
            () => Fixture.Window.DispatcherQueue.HasThreadAccess);

        Assert.True(hasThreadAccess);
    }

    [Fact]
    public async Task Cancellation_After_Enqueue_But_Before_Entry_Should_Prevent_Mutation()
    {
        var queue = Fixture.Window.DispatcherQueue;
        var dispatcher = new WinUiDispatcher(queue);
        var blockerStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var releaseBlocker = new ManualResetEventSlim();
        Assert.True(queue.TryEnqueue(DispatcherQueuePriority.High, () =>
        {
            blockerStarted.TrySetResult();
            releaseBlocker.Wait(TimeSpan.FromSeconds(2));
        }));
        await blockerStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        var mutated = false;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => dispatcher.RunAsync(
                () => mutated = true,
                cancellationToken: cancellation.Token));
        }
        finally
        {
            releaseBlocker.Set();
        }

        await Fixture.InvokeAsync(_ => true);
        Assert.False(mutated);
    }

    [Fact]
    public async Task Timeout_After_Entry_Should_Report_Outcome_Indeterminate_And_Keep_Serialization()
    {
        var dispatcher = new WinUiDispatcher(Fixture.Window.DispatcherQueue);
        var operationCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => dispatcher.RunAsync(
            () =>
            {
                Thread.Sleep(200);
                operationCompleted.TrySetResult();
                return true;
            },
            timeout: TimeSpan.FromMilliseconds(50)));

        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, exception.Code);
        var followUp = dispatcher.RunAsync(() => operationCompleted.Task.IsCompleted);
        Assert.True(await followUp.WaitAsync(TimeSpan.FromSeconds(2)));
    }
}
