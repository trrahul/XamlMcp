using XamlMcp.Maui.Platforms.Android;
using Xunit;

namespace XamlMcp.Maui.Tests.Android;

public sealed class AndroidAgentServerCleanupTests
{
    [Fact]
    public async Task Listener_Fault_Should_Remain_On_Completion_While_Subsequent_Cleanup_Completes_Normally()
    {
        var expected = new IOException("raw listener failure");
        var completion = Task.FromException(expected);
        var stopRequested = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var stoppingDisposed = 0;

        var cleanup = AndroidAgentServerCleanup.RunAsync(
            completion,
            stopRequested.Task,
            () => stoppingDisposed++);

        var failure = await Assert.ThrowsAsync<IOException>(() => completion);
        Assert.Same(expected, failure);
        Assert.False(cleanup.IsCompleted);
        stopRequested.SetResult();
        await cleanup;
        Assert.True(completion.IsFaulted);
        Assert.True(cleanup.IsCompletedSuccessfully);
        Assert.Equal(1, stoppingDisposed);
    }

    [Fact]
    public async Task Requested_Stop_Should_Complete_Cleanup_Normally()
    {
        var stoppingDisposed = 0;

        var cleanup = AndroidAgentServerCleanup.RunAsync(
            Task.CompletedTask,
            Task.CompletedTask,
            () => stoppingDisposed++);

        await cleanup;
        Assert.True(cleanup.IsCompletedSuccessfully);
        Assert.Equal(1, stoppingDisposed);
    }
}
