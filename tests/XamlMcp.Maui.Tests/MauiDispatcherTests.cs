using Microsoft.Maui.Dispatching;
using XamlMcp.Maui.Dispatch;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Maui.Tests;

public sealed class MauiDispatcherTests
{
    [Fact]
    public async Task Calling_RunAsync_On_The_Dispatcher_Thread_Should_Run_Inline()
    {
        var dispatcher = new FakeDispatcher(isDispatchRequired: false);

        var result = await new MauiDispatcher(dispatcher).RunAsync(() => 42);

        Assert.Equal(42, result);
        Assert.Equal(0, dispatcher.DispatchCount);
    }

    [Fact]
    public async Task Calling_RunAsync_Off_Thread_Should_Dispatch_The_Callback()
    {
        var dispatcher = new FakeDispatcher(isDispatchRequired: true);

        var result = await new MauiDispatcher(dispatcher).RunAsync(() => 42);

        Assert.Equal(42, result);
        Assert.Equal(1, dispatcher.DispatchCount);
    }

    [Fact]
    public async Task Refusing_Dispatch_Should_Return_App_Unresponsive()
    {
        var dispatcher = new FakeDispatcher(isDispatchRequired: true) { AcceptDispatch = false };

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(
            () => new MauiDispatcher(dispatcher).RunAsync(() => 42));

        Assert.Equal(InspectorErrorCode.AppUnresponsive, exception.Code);
    }

    [Fact]
    public async Task Timing_Out_Before_Callback_Entry_Should_Return_App_Unresponsive()
    {
        var dispatcher = new FakeDispatcher(isDispatchRequired: true) { HoldDispatch = true };
        var calls = 0;

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(
            () => new MauiDispatcher(dispatcher).RunAsync(
                () => { calls++; return 42; },
                TimeSpan.FromMilliseconds(10)));

        Assert.Equal(InspectorErrorCode.AppUnresponsive, exception.Code);
        dispatcher.Release();
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task Cancelling_Before_Callback_Entry_Should_Propagate_Cancellation()
    {
        var dispatcher = new FakeDispatcher(isDispatchRequired: true) { HoldDispatch = true };
        using var cancellation = new CancellationTokenSource();
        var calls = 0;

        var operation = new MauiDispatcher(dispatcher).RunAsync(
            () => { calls++; return 42; },
            cancellationToken: cancellation.Token);
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => operation);
        dispatcher.Release();
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task A_Callback_Exception_Should_Be_Propagated()
    {
        var dispatcher = new FakeDispatcher(isDispatchRequired: true);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new MauiDispatcher(dispatcher).RunAsync<int>(
                () => throw new InvalidOperationException("boom")));

        Assert.Equal("boom", exception.Message);
    }

    [Fact]
    public async Task An_Async_Callback_Should_Return_Its_Result()
    {
        var dispatcher = new FakeDispatcher(isDispatchRequired: false);

        var result = await new MauiDispatcher(dispatcher).RunAsync(
            _ => Task.FromResult(42));

        Assert.Equal(42, result);
    }

    [Fact]
    public async Task Timing_Out_After_Callback_Entry_Should_Return_Outcome_Indeterminate()
    {
        var dispatcher = new FakeDispatcher(isDispatchRequired: true)
        {
            RunDispatchAsynchronously = true,
        };
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var operation = new MauiDispatcher(dispatcher).RunAsync(
            async _ =>
            {
                entered.TrySetResult();
                await release.Task;
                return 42;
            },
            TimeSpan.FromMilliseconds(50));
        await entered.Task;

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => operation);

        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, exception.Code);
        release.TrySetResult();
    }

    [Fact]
    public async Task Concurrent_Calls_Should_Serialize()
    {
        var dispatcher = new MauiDispatcher(new FakeDispatcher(isDispatchRequired: false));
        var firstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var first = dispatcher.RunAsync(async _ =>
        {
            firstEntered.TrySetResult();
            await releaseFirst.Task;
            return 1;
        });
        await firstEntered.Task;
        var second = dispatcher.RunAsync(_ =>
        {
            secondEntered.TrySetResult();
            return Task.FromResult(2);
        });

        await Task.Delay(50);
        Assert.False(secondEntered.Task.IsCompleted);

        releaseFirst.TrySetResult();
        Assert.Equal(new[] { 1, 2 }, await Task.WhenAll(first, second));
    }

    [Fact]
    public async Task Cancellation_After_Entry_Should_Hold_Serialization_Until_Callback_Completes()
    {
        var dispatcher = new MauiDispatcher(new FakeDispatcher(isDispatchRequired: false));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();

        var first = dispatcher.RunAsync(
            async _ =>
            {
                entered.TrySetResult();
                await release.Task;
                return 1;
            },
            cancellationToken: cancellation.Token);
        await entered.Task;
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);

        var second = dispatcher.RunAsync(_ =>
        {
            secondEntered.TrySetResult();
            return Task.FromResult(2);
        });
        await Task.Delay(50);
        Assert.False(secondEntered.Task.IsCompleted);

        release.TrySetResult();
        Assert.Equal(2, await second);
    }

    private sealed class FakeDispatcher(bool isDispatchRequired) : IDispatcher
    {
        public bool AcceptDispatch { get; init; } = true;
        public bool HoldDispatch { get; init; }
        public bool RunDispatchAsynchronously { get; init; }
        public int DispatchCount { get; private set; }
        public bool IsDispatchRequired { get; } = isDispatchRequired;
        private Action? PendingAction { get; set; }

        public bool Dispatch(Action action)
        {
            DispatchCount++;
            if (!AcceptDispatch)
            {
                return false;
            }
            if (!HoldDispatch)
            {
                if (RunDispatchAsynchronously)
                {
                    _ = Task.Run(action);
                }
                else
                {
                    action();
                }
            }
            else
            {
                PendingAction = action;
            }
            return true;
        }

        public void Release()
        {
            var action = PendingAction;
            PendingAction = null;
            action?.Invoke();
        }

        public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);
        public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
    }
}
