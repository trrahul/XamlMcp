using Avalonia.Threading;
using AvaloniaAiInspector.Agent.Dispatch;
using AvaloniaAiInspector.Protocol;
using AvaloniaAiInspector.Protocol.JsonRpc;
using AvaloniaAiInspector.Tests.Compat;
using Xunit;

namespace AvaloniaAiInspector.Tests.Dispatch;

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
                await dispatcher.RunAsync<int>(
                    () => throw new InspectorRpcException(InspectorErrorCode.StaleNode, "gone"));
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
