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
            _ => { });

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
            callback => { registrations++; cleanup = callback; });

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
            _ => registrations++);

        lifetime.EnsureStarted();
        lifetime.Stop();
        lifetime.Stop();
        lifetime.EnsureStarted();

        Assert.Equal(2, servers.Count);
        Assert.Equal(1, servers[0].DisposeCount);
        Assert.Equal(0, servers[1].DisposeCount);
        Assert.Equal(1, registrations);
    }

    private sealed class RecordingServer : IMauiAgentServer
    {
        public List<string?> Titles { get; } = [];
        public int DisposeCount { get; private set; }

        public void RefreshMainWindowTitle(string? title) => Titles.Add(title);
        public void Dispose() => DisposeCount++;
    }
}
