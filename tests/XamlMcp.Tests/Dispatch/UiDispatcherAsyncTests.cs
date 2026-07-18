using XamlMcp.Avalonia.Dispatch;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Tests.Compat;
using Xunit;

namespace XamlMcp.Tests.Dispatch;

/// <summary>The async-operation overload added for §8.5: operations may await on the UI thread
/// (the settle window) without blocking it, under the same serialization gate and §4 abort
/// taxonomy as the sync overload.</summary>
public class UiDispatcherAsyncTests
{
    [Fact]
    public async Task Calling_RunAsync_With_An_Async_Operation_Should_Return_Its_Result()
    {
        var dispatcher = new UiDispatcher();

        var result = await HeadlessFixture.Dispatch(
            async () => await dispatcher.RunAsync(async () =>
            {
                await Task.Delay(10);
                return 42;
            }));

        Assert.Equal(42, result);
    }

    [Fact]
    public async Task Calling_RunAsync_Should_Serialize_Async_Operations()
    {
        var dispatcher = new UiDispatcher();

        var log = await HeadlessFixture.Dispatch(async () =>
        {
            var entries = new List<string>();
            var release = new TaskCompletionSource();
            var first = dispatcher.RunAsync(async () =>
            {
                entries.Add("first-start");
                await release.Task;
                entries.Add("first-end");
                return 1;
            });
            var second = dispatcher.RunAsync(() =>
            {
                entries.Add("second");
                return 2;
            });

            // Give the second operation every chance to run early if serialization were broken.
            await Task.Delay(50);
            entries.Add("released");
            release.SetResult();

            await Task.WhenAll(first, second);
            return string.Join(",", entries);
        });

        Assert.Equal("first-start,released,first-end,second", log);
    }

    [Fact]
    public async Task An_Async_Operation_Exceeding_The_Timeout_After_Starting_Should_Report_Outcome_Indeterminate()
    {
        var dispatcher = new UiDispatcher();

        var code = await HeadlessFixture.Dispatch(async () =>
        {
            var never = new TaskCompletionSource<int>();
            try
            {
                await dispatcher.RunAsync(
                    async () => await never.Task, TimeSpan.FromMilliseconds(100));
                return (InspectorErrorCode?)null;
            }
            catch (InspectorRpcException ex)
            {
                never.SetResult(0); // let the abandoned operation finish so it is observed
                return ex.Code;
            }
        });

        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, code);
    }

    [Fact]
    public async Task An_Async_Operation_That_Throws_Should_Propagate_The_Exception()
    {
        var dispatcher = new UiDispatcher();

        var code = await HeadlessFixture.Dispatch(async () =>
        {
            try
            {
                await dispatcher.RunAsync<int>(async () =>
                {
                    await Task.Delay(1);
                    throw new InspectorRpcException(InspectorErrorCode.StaleNode, "gone");
                });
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
