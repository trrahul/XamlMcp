using XamlMcp.Agent.Hosting;
using Xunit;

namespace XamlMcp.Tests.Hosting;

public sealed class LazyAttachmentMonitorTests
{
    [Fact]
    public void EnsureStarted_Should_Start_Exactly_Once()
    {
        var starts = 0;
        var subscription = new CountingSubscription();
        using var monitor = new LazyAttachmentMonitor(() =>
        {
            starts++;
            return subscription;
        });

        Assert.Equal(0, starts);

        monitor.EnsureStarted();
        monitor.EnsureStarted();

        Assert.Equal(1, starts);
    }

    [Fact]
    public void Dispose_Should_Dispose_A_Started_Monitor_Exactly_Once()
    {
        var subscription = new CountingSubscription();
        var monitor = new LazyAttachmentMonitor(() => subscription);
        monitor.EnsureStarted();

        monitor.Dispose();
        monitor.Dispose();
        monitor.EnsureStarted();

        Assert.Equal(1, subscription.DisposeCount);
    }

    private sealed class CountingSubscription : IDisposable
    {
        public int DisposeCount { get; private set; }
        public void Dispose() => DisposeCount++;
    }
}
