using System.Windows.Threading;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Dispatch;
using Xunit;

namespace XamlMcp.Wpf.Tests.Dispatch;

public sealed class WpfDispatcherTests
{
    [Fact]
    public async Task Repeated_Fixture_Disposal_Should_Terminate_Every_STA_Thread()
    {
        for (var iteration = 0; iteration < 3; iteration++)
        {
            var fixture = new WpfStaFixture();

            await fixture.DisposeAsync();

            Assert.False(fixture.IsThreadAlive);
        }
    }

    [Fact]
    public async Task RunAsync_Should_Execute_On_The_Fixture_Dispatcher()
    {
        await using var fixture = new WpfStaFixture();
        var dispatcher = new WpfDispatcher(fixture.Dispatcher);

        var result = await dispatcher.RunAsync(() =>
            (Dispatcher.CurrentDispatcher.Thread.ManagedThreadId, fixture.Dispatcher.CheckAccess()));

        Assert.Equal(fixture.ThreadId, result.ManagedThreadId);
        Assert.True(result.Item2);
    }

    [Fact]
    public async Task A_Queued_Operation_That_Times_Out_Should_Report_AppUnresponsive_And_Not_Run()
    {
        await using var fixture = new WpfStaFixture();
        var dispatcher = new WpfDispatcher(fixture.Dispatcher);
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var ran = false;
        _ = fixture.Dispatcher.BeginInvoke(DispatcherPriority.Send, () =>
        {
            started.Set();
            release.Wait();
        });
        Assert.True(started.Wait(TimeSpan.FromSeconds(5)));

        InspectorRpcException exception;
        try
        {
            exception = await Assert.ThrowsAsync<InspectorRpcException>(() =>
                dispatcher.RunAsync(() => { ran = true; return 1; }, TimeSpan.FromMilliseconds(100)));
        }
        finally
        {
            release.Set();
        }
        await fixture.InvokeAsync(() => 0);

        Assert.Equal(InspectorErrorCode.AppUnresponsive, exception.Code);
        Assert.False(ran);
    }

    [Fact]
    public async Task A_Started_Operation_That_Times_Out_Should_Report_OutcomeIndeterminate()
    {
        await using var fixture = new WpfStaFixture();
        var dispatcher = new WpfDispatcher(fixture.Dispatcher);
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();

        InspectorRpcException exception;
        try
        {
            exception = await Assert.ThrowsAsync<InspectorRpcException>(() =>
                dispatcher.RunAsync(() =>
                {
                    started.Set();
                    release.Wait();
                    return 1;
                }, TimeSpan.FromMilliseconds(100)));
        }
        finally
        {
            release.Set();
        }
        Assert.True(started.IsSet);
        await fixture.InvokeAsync(() => 0);

        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, exception.Code);
    }

    [Fact]
    public async Task Caller_Cancellation_Should_Abort_Queued_Work()
    {
        await using var fixture = new WpfStaFixture();
        var dispatcher = new WpfDispatcher(fixture.Dispatcher);
        using var blocked = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var ran = false;
        _ = fixture.Dispatcher.BeginInvoke(DispatcherPriority.Send, () =>
        {
            blocked.Set();
            release.Wait();
        });
        Assert.True(blocked.Wait(TimeSpan.FromSeconds(5)));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                dispatcher.RunAsync(() => { ran = true; return 1; }, TimeSpan.FromSeconds(30), cancellation.Token));
        }
        finally
        {
            release.Set();
        }
        await fixture.InvokeAsync(() => 0);

        Assert.False(ran);
    }

    [Fact]
    public async Task Async_Operations_Should_Serialize_Through_One_Gate()
    {
        await using var fixture = new WpfStaFixture();
        var dispatcher = new WpfDispatcher(fixture.Dispatcher);
        var log = new List<string>();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var first = dispatcher.RunAsync(async () =>
        {
            log.Add("first-start");
            await release.Task;
            log.Add("first-end");
            return 1;
        });
        var second = dispatcher.RunAsync(() =>
        {
            log.Add("second");
            return 2;
        });
        await Task.Delay(50);
        release.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal(["first-start", "first-end", "second"], log);
    }
}
