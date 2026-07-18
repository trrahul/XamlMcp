using Avalonia.Threading;
using XamlMcp.Avalonia.Dispatch;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Tests.Compat;
using Xunit;

namespace XamlMcp.Tests.Dispatch;

public class UiDispatcherTests
{
    [Fact]
    public async Task RunAsync_Should_Execute_On_The_UI_Thread_And_Return()
    {
        var dispatcher = new UiDispatcher();

        var onUiThread = await HeadlessFixture.Dispatch(
            async () => await dispatcher.RunAsync(() => Dispatcher.UIThread.CheckAccess()));

        Assert.True(onUiThread);
    }

    [Fact]
    public async Task A_Queued_Operation_That_Never_Starts_Should_Error_App_Unresponsive()
    {
        var dispatcher = new UiDispatcher();

        var code = await HeadlessFixture.Dispatch(async () =>
        {
            // Occupy the UI thread with a job that blocks it long enough for the timeout to
            // expire before our operation can start.
            Dispatcher.UIThread.Post(() => Thread.Sleep(1000));
            try
            {
                await dispatcher.RunAsync(() => 1, TimeSpan.FromMilliseconds(100));
                return (InspectorErrorCode?)null;
            }
            catch (InspectorRpcException ex)
            {
                return ex.Code;
            }
        });

        Assert.Equal(InspectorErrorCode.AppUnresponsive, code);
    }

    [Fact]
    public async Task Caller_Cancellation_Should_Abort_A_Queued_Operation()
    {
        var dispatcher = new UiDispatcher();
        var ran = false;

        var threw = await HeadlessFixture.Dispatch(async () =>
        {
            // Occupy the UI thread with a job that blocks it long enough for our cancellation
            // to fire before the queued operation could ever start.
            Dispatcher.UIThread.Post(() => Thread.Sleep(500));

            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
            try
            {
                await dispatcher.RunAsync(() => { ran = true; return 1; }, TimeSpan.FromSeconds(30), cts.Token);
                return false;
            }
            catch (OperationCanceledException)
            {
                return true;
            }
        });

        Assert.True(threw);

        // Drain the queue: dispatch a final no-op through the fixture so the now-unblocked UI
        // thread processes anything left over (the aborted operation must not be among it)
        // before we assert the flag.
        await HeadlessFixture.Dispatch(() => 0);

        Assert.False(ran);
    }

    [Fact]
    public async Task An_Operation_That_Started_But_Overran_Should_Error_Outcome_Indeterminate()
    {
        var dispatcher = new UiDispatcher();

        var code = await HeadlessFixture.Dispatch(async () =>
        {
            try
            {
                await dispatcher.RunAsync(
                    () =>
                    {
                        Thread.Sleep(1000);
                        return 1;
                    },
                    TimeSpan.FromMilliseconds(100));
                return (InspectorErrorCode?)null;
            }
            catch (InspectorRpcException ex)
            {
                return ex.Code;
            }
        });

        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, code);
    }

    [Fact]
    public async Task Operations_Should_Serialize_One_In_Flight_At_A_Time()
    {
        var dispatcher = new UiDispatcher();

        var log = await HeadlessFixture.Dispatch(async () =>
        {
            var entries = new List<string>();
            var first = dispatcher.RunAsync(() =>
            {
                entries.Add("first-start");
                Thread.Sleep(50);
                entries.Add("first-end");
                return 1;
            });
            var second = dispatcher.RunAsync(() =>
            {
                entries.Add("second-start");
                entries.Add("second-end");
                return 2;
            });
            await Task.WhenAll(first, second);
            return string.Join(",", entries);
        });

        Assert.Equal("first-start,first-end,second-start,second-end", log);
    }

    [Fact]
    public async Task Handler_Exceptions_Should_Propagate_Unchanged()
    {
        var dispatcher = new UiDispatcher();

        var code = await HeadlessFixture.Dispatch(async () =>
        {
            try
            {
                // Explicitly typed: a throw-only lambda is convertible to both the sync and
                // async overloads, so inference alone is ambiguous.
                Func<int> operation = () => throw new InspectorRpcException(InspectorErrorCode.StaleNode, "gone");
                await dispatcher.RunAsync(operation);
                return (InspectorErrorCode?)null;
            }
            catch (InspectorRpcException ex)
            {
                return ex.Code;
            }
        });

        Assert.Equal(InspectorErrorCode.StaleNode, code);
    }
}
