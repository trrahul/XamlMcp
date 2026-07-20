using Xunit;

namespace XamlMcp.Maui.Tests.Attach;

public sealed class MauiAgentLifetimeTests
{
    [Fact]
    public void Ensuring_Start_Twice_Should_Start_Once_And_Refresh_The_Title_Twice()
    {
        var server = new RecordingServer();
        var starts = 0;
        var title = "First";
        var lifetime = new MauiAgentLifetime(
            () => { starts++; return server; },
            () => title,
            _ => { },
            () => { });

        lifetime.EnsureStarted();
        title = "Second";
        lifetime.EnsureStarted();

        Assert.Equal(1, starts);
        Assert.Equal(["First", "Second"], server.Titles);
    }

    [Fact]
    public void Ensuring_Start_Should_Register_One_Cleanup_That_Disposes_The_Server()
    {
        var server = new RecordingServer();
        Action? cleanup = null;
        var registrations = 0;
        var lifetime = new MauiAgentLifetime(
            () => server,
            () => null,
            callback => { registrations++; cleanup = callback; },
            () => { });

        lifetime.EnsureStarted();
        lifetime.EnsureStarted();
        Assert.Equal(1, registrations);

        Assert.NotNull(cleanup);
        cleanup();

        Assert.Equal(1, server.DisposeCount);
    }

    [Fact]
    public void Stop_Should_Dispose_And_Allow_A_Later_Restart_Without_Duplicate_Cleanup()
    {
        var servers = new List<RecordingServer>();
        var registrations = 0;
        var lifetime = new MauiAgentLifetime(
            () =>
            {
                var server = new RecordingServer();
                servers.Add(server);
                return server;
            },
            () => null,
            _ => registrations++,
            () => { });

        lifetime.EnsureStarted();
        lifetime.Stop();
        lifetime.Stop();
        lifetime.EnsureStarted();

        Assert.Equal(2, servers.Count);
        Assert.Equal(1, servers[0].DisposeCount);
        Assert.Equal(0, servers[1].DisposeCount);
        Assert.Equal(1, registrations);
    }

    [Fact]
    public async Task Unexpected_Server_Fault_Should_Report_Clear_Dispose_And_Allow_Restart()
    {
        var servers = new List<RecordingServer>();
        var faultReported = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var lifetime = new MauiAgentLifetime(
            () =>
            {
                var server = new RecordingServer();
                servers.Add(server);
                return server;
            },
            () => null,
            _ => { },
            () => faultReported.TrySetResult());

        lifetime.EnsureStarted();
        servers[0].Fail(new IOException("secret/device/path"));
        await faultReported.Task.WaitAsync(TimeSpan.FromSeconds(5));
        lifetime.EnsureStarted();

        Assert.Equal(2, servers.Count);
        Assert.Equal(1, servers[0].DisposeCount);
        Assert.Equal(0, servers[1].DisposeCount);
    }

    [Fact]
    public async Task Requested_Stop_Should_Complete_Normally_Without_Reporting_A_Fault()
    {
        var server = new RecordingServer();
        var faults = 0;
        var lifetime = new MauiAgentLifetime(
            () => server,
            () => null,
            _ => { },
            () => Interlocked.Increment(ref faults));

        lifetime.EnsureStarted();
        lifetime.Stop();
        await server.Completion.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(0, faults);
        Assert.Equal(1, server.DisposeCount);
    }

    [Fact]
    public async Task Fault_From_Stopped_Server_Should_Not_Clear_Replacement()
    {
        var servers = new List<RecordingServer>();
        var lifetime = new MauiAgentLifetime(
            () =>
            {
                var server = new RecordingServer(completeWhenDisposed: false);
                servers.Add(server);
                return server;
            },
            () => null,
            _ => { },
            () => { });

        lifetime.EnsureStarted();
        lifetime.Stop();
        lifetime.EnsureStarted();
        servers[0].Fail(new IOException("late failure"));
        await Assert.ThrowsAsync<IOException>(
            () => servers[0].Completion.WaitAsync(TimeSpan.FromSeconds(5)));
        lifetime.EnsureStarted();

        Assert.Equal(2, servers.Count);
        Assert.Equal(2, servers[1].Titles.Count);
    }

    [Fact]
    public void Already_Faulted_Started_Server_Should_Not_Race_Initial_Title_Refresh()
    {
        var first = new RecordingServer();
        first.Fail(new IOException("startup listener fault"));
        var second = new RecordingServer();
        var servers = new Queue<RecordingServer>([first, second]);
        var lifetime = new MauiAgentLifetime(
            () => servers.Dequeue(),
            () => "Main",
            _ => { },
            () => { });

        lifetime.EnsureStarted();
        lifetime.EnsureStarted();

        Assert.Equal(1, first.DisposeCount);
        Assert.Equal(["Main"], second.Titles);
    }

    [Fact]
    public async Task Fault_Observer_Should_Contain_A_Failed_Adapter_Dispose_And_Allow_Restart()
    {
        var first = new RecordingServer(throwOnDispose: true);
        var second = new RecordingServer();
        var servers = new Queue<RecordingServer>([first, second]);
        var faultReported = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var lifetime = new MauiAgentLifetime(
            () => servers.Dequeue(),
            () => null,
            _ => { },
            () => faultReported.TrySetResult());

        lifetime.EnsureStarted();
        first.Fail(new IOException("listener failed"));
        await faultReported.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await first.DisposeAttempted.WaitAsync(TimeSpan.FromSeconds(5));
        lifetime.EnsureStarted();

        Assert.Equal(1, first.DisposeCount);
        Assert.Single(second.Titles);
    }

    private sealed class RecordingServer(
        bool completeWhenDisposed = true,
        bool throwOnDispose = false) : IMauiAgentServer
    {
        private readonly TaskCompletionSource _completion = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _disposeAttempted = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public List<string?> Titles { get; } = [];
        public int DisposeCount { get; private set; }
        public Task Completion => _completion.Task;
        public Task DisposeAttempted => _disposeAttempted.Task;

        public void RefreshMainWindowTitle(string? title) => Titles.Add(title);
        public void Dispose()
        {
            DisposeCount++;
            _disposeAttempted.TrySetResult();
            if (completeWhenDisposed) { _completion.TrySetResult(); }
            if (throwOnDispose) { throw new IOException("raw adapter teardown path"); }
        }

        public void Fail(Exception exception) => _completion.TrySetException(exception);
    }
}
