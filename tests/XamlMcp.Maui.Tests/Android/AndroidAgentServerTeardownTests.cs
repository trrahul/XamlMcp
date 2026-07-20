using XamlMcp.Maui.Platforms.Android;
using Xunit;

namespace XamlMcp.Maui.Tests.Android;

public sealed class AndroidAgentServerTeardownTests
{
    [Fact]
    public async Task Early_Teardown_Failure_Should_Not_Block_Cleanup_Or_Replace_Completion_Fault()
    {
        var listenerFailure = new IOException("authoritative listener failure");
        var completion = Task.FromException(listenerFailure);
        var stopRequested = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var stoppingDisposals = 0;
        var cleanup = AndroidAgentServerCleanup.RunAsync(
            completion,
            stopRequested.Task,
            () => stoppingDisposals++);
        var operations = new List<string>();
        var teardown = new AndroidAgentServerTeardown(
            () =>
            {
                operations.Add("cancel");
                throw new IOException("raw teardown path");
            },
            () => operations.Add("listener"),
            () => operations.Add("client"),
            () => operations.Add("descriptor"),
            () =>
            {
                operations.Add("signal");
                stopRequested.TrySetResult();
            });

        var teardownFailure = Assert.Throws<AggregateException>(teardown.Dispose);
        teardown.Dispose();

        await cleanup;
        var observedListenerFailure = await Assert.ThrowsAsync<IOException>(() => completion);
        Assert.Same(listenerFailure, observedListenerFailure);
        Assert.Equal(["cancel", "listener", "client", "descriptor", "signal"], operations);
        Assert.True(stopRequested.Task.IsCompletedSuccessfully);
        Assert.True(cleanup.IsCompletedSuccessfully);
        Assert.Equal(1, stoppingDisposals);
        Assert.DoesNotContain("raw teardown path", teardownFailure.ToString(), StringComparison.Ordinal);
    }
}
