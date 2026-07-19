using Microsoft.UI.Dispatching;

namespace M14.WinUI.Spikes.Cases;

internal sealed class DispatcherCase : ISpikeCase
{
    public string Id => "dispatcher";

    public async Task RunAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        var queue = context.Window.DispatcherQueue;
        SpikeAssert.True(queue.HasThreadAccess, "Dispatcher case did not start on the UI thread.");
        SpikeAssert.True(
            typeof(DispatcherQueue).GetMethods()
                .Where(method => method.Name == nameof(DispatcherQueue.TryEnqueue))
                .All(method => method.ReturnType == typeof(bool)),
            "TryEnqueue unexpectedly exposes an operation handle.");

        var normalCompletion = NewCompletion();
        SpikeAssert.True(
            queue.TryEnqueue(() => normalCompletion.TrySetResult()),
            "DispatcherQueue rejected normal work.");
        await normalCompletion.Task.WaitAsync(cancellationToken);

        var blockerStarted = NewCompletion();
        var blockerEnded = NewCompletion();
        var queuedStarted = false;
        var queuedCompletion = NewCompletion();
        var queuedDeadline = Task.Run(async () =>
        {
            await blockerStarted.Task;
            await Task.Delay(100, cancellationToken);
            return queuedStarted;
        }, cancellationToken);

        SpikeAssert.True(
            queue.TryEnqueue(DispatcherQueuePriority.High, () =>
            {
                blockerStarted.TrySetResult();
                Thread.Sleep(300);
                blockerEnded.TrySetResult();
            }),
            "DispatcherQueue rejected blocker work.");
        SpikeAssert.True(
            queue.TryEnqueue(DispatcherQueuePriority.Low, () =>
            {
                queuedStarted = true;
                queuedCompletion.TrySetResult();
            }),
            "DispatcherQueue rejected queued work.");

        var queuedStartedWithinDeadline = await queuedDeadline;
        SpikeAssert.True(
            !queuedStartedWithinDeadline,
            "Queued work started while earlier UI-thread work still blocked the queue.");
        await blockerEnded.Task.WaitAsync(cancellationToken);
        await queuedCompletion.Task.WaitAsync(cancellationToken);

        var longWorkStarted = NewCompletion();
        var longWorkCompleted = NewCompletion();
        var startedDeadline = Task.Run(async () =>
        {
            await longWorkStarted.Task;
            await Task.Delay(100, cancellationToken);
            return !longWorkCompleted.Task.IsCompleted;
        }, cancellationToken);

        SpikeAssert.True(
            queue.TryEnqueue(() =>
            {
                longWorkStarted.TrySetResult();
                Thread.Sleep(300);
                longWorkCompleted.TrySetResult();
            }),
            "DispatcherQueue rejected long-running work.");

        SpikeAssert.True(await startedDeadline, "Long-running work completed before the timeout probe.");
        await longWorkCompleted.Task.WaitAsync(cancellationToken);

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var cancelledWorkRan = false;
        if (!cancelled.IsCancellationRequested)
        {
            queue.TryEnqueue(() => cancelledWorkRan = true);
        }

        SpikeAssert.True(!cancelledWorkRan, "Pre-cancelled work reached DispatcherQueue.");
    }

    private static TaskCompletionSource NewCompletion() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}
