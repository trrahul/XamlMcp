using Xunit;

namespace XamlMcp.Maui.Tests.Android;

public sealed class AndroidMauiHostingSourceTests
{
    [Fact]
    public void Server_Should_Bind_Only_Loopback_Then_Write_Inside_App_Private_Files()
    {
        var source = Read("AndroidMauiAgentServer.cs");

        Assert.Contains("new TcpListener(IPAddress.Loopback, 0)", source, StringComparison.Ordinal);
        Assert.DoesNotContain("IPAddress.Any", source, StringComparison.Ordinal);
        Assert.DoesNotContain("IPAddress.IPv6Any", source, StringComparison.Ordinal);
        Assert.Contains("FileSystem.AppDataDirectory", source, StringComparison.Ordinal);
        Assert.Contains("StreamAgentServer.RunConnectionAsync", source, StringComparison.Ordinal);
        Assert.Contains("_activeClient", source, StringComparison.Ordinal);
        Assert.Contains("activeClient?.Dispose()", source, StringComparison.Ordinal);
        Assert.True(
            source.IndexOf("listener.Start", StringComparison.Ordinal)
            < source.IndexOf("store.Write", StringComparison.Ordinal));
    }

    [Fact]
    public void Lifecycle_Should_Register_All_Owned_Activity_Transitions_And_Stop_On_Last_Destroy()
    {
        var source = Read("AndroidMauiLifecycle.cs");

        foreach (var callback in new[] { ".OnCreate", ".OnResume", ".OnPause", ".OnStop", ".OnDestroy" })
        {
            Assert.Contains(callback, source, StringComparison.Ordinal);
        }
        Assert.Contains("MauiAgentRuntime.EnsureStarted", source, StringComparison.Ordinal);
        Assert.Contains("MauiAgentRuntime.Stop", source, StringComparison.Ordinal);
        Assert.Contains("window.Handler?.PlatformView", source, StringComparison.Ordinal);
        Assert.Contains("TryStartAgent", source, StringComparison.Ordinal);
        Assert.Contains("agent-start-failed", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Android_Adapter_Dispose_Should_Not_Synchronously_Wait_For_Async_Server_Shutdown()
    {
        var source = Read("MauiTargetAgent.cs");

        Assert.Contains("server.Dispose()", source, StringComparison.Ordinal);
        Assert.DoesNotContain("GetAwaiter().GetResult()", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Server_Should_Delegate_Connection_Recovery_And_Expose_Its_Completion()
    {
        var source = Read("AndroidMauiAgentServer.cs");

        Assert.Contains("AndroidAgentConnectionLoop.RunAsync", source, StringComparison.Ordinal);
        Assert.Contains("public Task Completion => _shutdown;", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Server_Should_Surface_Unexpected_Accept_Faults_Without_Duplicating_Cleanup_Faults()
    {
        var source = Read("AndroidMauiAgentServer.cs");
        var observerStart = source.IndexOf(
            "private async Task CompleteShutdownAsync()", StringComparison.Ordinal);
        var observer = source[observerStart..];

        Assert.DoesNotContain("catch (Exception) { }", observer, StringComparison.Ordinal);
        Assert.Contains("Dispose();", observer, StringComparison.Ordinal);
        Assert.Contains("throw;", observer, StringComparison.Ordinal);
        Assert.Contains("AndroidAgentServerCleanup.RunAsync", source, StringComparison.Ordinal);
        Assert.Contains("new AndroidAgentServerTeardown", source, StringComparison.Ordinal);
        Assert.Contains("=> _teardown.Dispose()", source, StringComparison.Ordinal);
        Assert.Contains("await _cleanup.ConfigureAwait(false)", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Task.WhenAll(_shutdown", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Android_Adapter_Should_Report_A_Constant_Sanitized_Server_Failure()
    {
        var source = Read("MauiTargetAgent.cs");

        Assert.Contains("agent-server-failed", source, StringComparison.Ordinal);
        Assert.Contains("/android/agent", source, StringComparison.Ordinal);
        Assert.DoesNotContain("exception.Message", source, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("exception.ToString", source, StringComparison.OrdinalIgnoreCase);
    }

    private static string Read(string fileName)
        => File.ReadAllText(Path.Combine(
            RepoRoot(), "src", "XamlMcp.Maui", "Platforms", "Android", fileName));

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "XamlMcp.slnx")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName
            ?? throw new InvalidOperationException("Could not locate XamlMcp.slnx.");
    }
}
