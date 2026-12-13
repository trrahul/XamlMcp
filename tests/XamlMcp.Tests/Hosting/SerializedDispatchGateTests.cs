using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Tests.Hosting;

/// <summary>
/// Deterministic unit tests for the shared serialized dispatch gate. Every timeout is driven
/// through an injected delay (no wall-clock <see cref="Task.Delay(TimeSpan)"/>), with queued entry
/// and operation completion controlled explicitly.
/// </summary>
public sealed class SerializedDispatchGateTests
{
    [Fact]
    public async Task An_Abortable_Operation_That_Completes_Should_Return_Its_Result()
    {
        var gate = new SerializedDispatchGate("Test", new FakeDelay().Create);

        var result = await gate.RunAsync(() => (Task.FromResult(7), (Func<bool>)(() => true)));

        Assert.Equal(7, result);
    }

    [Fact]
    public async Task A_TryEnqueue_Operation_That_Completes_Should_Return_Its_Result()
    {
        var gate = new SerializedDispatchGate("Test", new FakeDelay().Create);

        var result = await gate.RunAsync(
            () => Task.FromResult(7),
            RunInline);

        Assert.Equal(7, result);
    }

    [Fact]
    public async Task A_Second_Operation_Should_Wait_Until_The_First_Releases_The_Gate()
    {
        var gate = new SerializedDispatchGate("Test", new FakeDelay().Create);
        var firstRelease = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = false;

        var first = gate.RunAsync(() => firstRelease.Task, RunInline);
        var second = gate.RunAsync(
            () => { secondEntered = true; return Task.FromResult(2); },
            RunInline);

        // The gate is held by the still-running first operation: the second cannot enter.
        Assert.False(second.IsCompleted);
        Assert.False(secondEntered);

        firstRelease.SetResult(1);
        Assert.Equal(1, await first);
        Assert.Equal(2, await second);
        Assert.True(secondEntered);
    }

    [Fact]
    public async Task A_Rejected_Enqueue_Should_Report_App_Unresponsive()
    {
        var gate = new SerializedDispatchGate("Test", new FakeDelay().Create);

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(
            () => gate.RunAsync(() => Task.FromResult(1), _ => false));

        Assert.Equal(InspectorErrorCode.AppUnresponsive, exception.Code);
    }

    [Fact]
    public async Task A_TryEnqueue_Operation_That_Never_Enters_Should_Report_App_Unresponsive()
    {
        var delay = new FakeDelay();
        var gate = new SerializedDispatchGate("Test", delay.Create);

        // Accept the enqueue but never run the entry callback: the operation stays Pending.
        var operation = gate.RunAsync(() => Task.FromResult(1), _ => true);
        delay.Fire();

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => operation);
        Assert.Equal(InspectorErrorCode.AppUnresponsive, exception.Code);
    }

    [Fact]
    public async Task An_Abortable_Operation_That_Never_Starts_Should_Report_App_Unresponsive()
    {
        var delay = new FakeDelay();
        var gate = new SerializedDispatchGate("Test", delay.Create);
        var never = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

        // TryAbort() == true: the operation was still queued and never started.
        var operation = gate.RunAsync(() => (never.Task, (Func<bool>)(() => true)));
        delay.Fire();

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => operation);
        Assert.Equal(InspectorErrorCode.AppUnresponsive, exception.Code);
    }

    [Fact]
    public async Task A_TryEnqueue_Operation_That_Enters_But_Overruns_Should_Report_Outcome_Indeterminate()
    {
        var delay = new FakeDelay();
        var gate = new SerializedDispatchGate("Test", delay.Create);
        var never = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

        // The entry runs inline (state -> Entered) but the operation never finishes.
        var operation = gate.RunAsync(() => never.Task, RunInline);
        delay.Fire();

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => operation);
        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, exception.Code);
    }

    [Fact]
    public async Task An_Abortable_Operation_That_Already_Started_Should_Report_Outcome_Indeterminate()
    {
        var delay = new FakeDelay();
        var gate = new SerializedDispatchGate("Test", delay.Create);
        var never = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

        // TryAbort() == false: the operation had already begun running.
        var operation = gate.RunAsync(() => (never.Task, (Func<bool>)(() => false)));
        delay.Fire();

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => operation);
        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, exception.Code);
    }

    [Fact]
    public async Task A_Timed_Out_Operation_Should_Release_The_Gate_Only_After_It_Completes()
    {
        var delay = new FakeDelay();
        var gate = new SerializedDispatchGate("Test", delay.Create);
        var firstOperation = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = false;

        var first = gate.RunAsync(() => firstOperation.Task, RunInline);
        delay.Fire();
        var timeout = await Assert.ThrowsAsync<InspectorRpcException>(() => first);
        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, timeout.Code);

        // The abandoned operation is still running, so the gate stays closed: the next request waits.
        var second = gate.RunAsync(
            () => { secondEntered = true; return Task.FromResult(2); },
            RunInline);
        Assert.False(second.IsCompleted);
        Assert.False(secondEntered);

        // Only when the abandoned operation finishes does the gate open for the queued request.
        firstOperation.SetResult(1);
        Assert.Equal(2, await second);
        Assert.True(secondEntered);
    }

    [Fact]
    public async Task Caller_Cancellation_Should_Win_Over_A_Timeout()
    {
        var delay = new FakeDelay();
        var gate = new SerializedDispatchGate("Test", delay.Create);
        using var cancellation = new CancellationTokenSource();

        // Both the caller cancellation and the timeout are pending; cancellation is classified first.
        var operation = gate.RunAsync(() => Task.FromResult(1), _ => true, cancellationToken: cancellation.Token);
        cancellation.Cancel();
        delay.Fire();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation);
    }

    [Fact]
    public async Task A_Fast_Path_Completion_Should_Cancel_The_Delay()
    {
        var delay = new FakeDelay();
        var gate = new SerializedDispatchGate("Test", delay.Create);

        // The operation completes immediately, so the delay's linked token must be cancelled rather
        // than left running as a live timer.
        var result = await gate.RunAsync(() => (Task.FromResult(7), (Func<bool>)(() => true)));

        Assert.Equal(7, result);
        Assert.True(delay.TokenWasCancelled);
    }

    [Fact]
    public async Task A_Late_Completion_After_A_Failed_Abandon_Should_Return_The_Result()
    {
        var delay = new FakeDelay();
        Action? queuedEntry = null;
        var beforeAbandonCalls = 0;
        var gate = new SerializedDispatchGate("Test", delay.Create, beforeAbandon: () =>
        {
            beforeAbandonCalls++;
            Assert.NotNull(queuedEntry);
            // The timeout has already won. Enter and finish synchronously before the abandon CAS,
            // so its failed Pending -> Abandoned transition must recheck the completed result.
            queuedEntry();
        });

        var operation = gate.RunAsync(() => Task.FromResult(42), enter =>
        {
            queuedEntry = enter;
            return true;
        });

        Assert.False(operation.IsCompleted);
        delay.Fire();

        Assert.Equal(42, await operation);
        Assert.Equal(1, beforeAbandonCalls);
        Assert.False(delay.TokenWasCancelled);

        // Returning the late result must also release the gate for subsequent work.
        var next = gate.RunAsync(() => Task.FromResult(7), RunInline);
        Assert.True(next.IsCompletedSuccessfully);
        Assert.Equal(7, await next);
        Assert.Equal(1, beforeAbandonCalls);
    }

    [Fact]
    public async Task An_Abortable_Late_Completion_After_A_Failed_Abort_Should_Return_The_Result()
    {
        var delay = new FakeDelay();
        var gate = new SerializedDispatchGate("Test", delay.Create);
        var completion = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

        var operation = gate.RunAsync(() =>
            (completion.Task, (Func<bool>)(() =>
            {
                completion.SetResult(42);
                return false;
            })));

        delay.Fire();

        Assert.Equal(42, await operation);
    }

    // Runs the gate's entry callback synchronously, modelling an enqueue that is accepted and
    // scheduled immediately.
    private static bool RunInline(Action enter)
    {
        enter();
        return true;
    }

    // Fired explicitly via Fire(), so tests choose when a timeout becomes eligible to win.
    // Continuation scheduling is not controlled by this completion source.
    private sealed class FakeDelay
    {
        private readonly TaskCompletionSource _fired = new();
        private CancellationToken _token;

        public bool TokenWasCancelled => _token.IsCancellationRequested;

        public Task Create(TimeSpan timeout, CancellationToken token)
        {
            _token = token;
            return _fired.Task;
        }

        public void Fire() => _fired.TrySetResult();
    }
}
