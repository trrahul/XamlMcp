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
    public void Server_Should_Recover_From_Accepted_Client_Failures_Without_Hiding_Accept_Faults()
    {
        var source = Read("AndroidMauiAgentServer.cs");
        var acceptStart = source.IndexOf(
            "client = await _listener.AcceptTcpClientAsync", StringComparison.Ordinal);
        var clientStart = source.IndexOf("lock (_clientGate)", acceptStart, StringComparison.Ordinal);
        var accept = source[acceptStart..clientStart];
        var clientEnd = source.IndexOf("finally", clientStart, StringComparison.Ordinal);
        var client = source[clientStart..clientEnd];

        Assert.Contains(
            "catch (ObjectDisposedException) when (stopping.IsCancellationRequested)",
            accept,
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            "catch (ObjectDisposedException) { return; }",
            accept,
            StringComparison.Ordinal);
        foreach (var exception in new[] { "SocketException", "IOException", "ObjectDisposedException" })
        {
            Assert.Contains($"catch ({exception})", client, StringComparison.Ordinal);
            Assert.DoesNotContain($"catch ({exception}) when", client, StringComparison.Ordinal);
        }
        Assert.Contains("continue;", client, StringComparison.Ordinal);
    }

    [Fact]
    public void Server_Should_Surface_Unexpected_Accept_Faults_And_Complete_Cleanup()
    {
        var source = Read("AndroidMauiAgentServer.cs");
        var observerStart = source.IndexOf(
            "private async Task CompleteShutdownAsync()", StringComparison.Ordinal);
        var cleanupStart = source.IndexOf(
            "private async Task CleanupAsync()", observerStart, StringComparison.Ordinal);
        var observer = source[observerStart..cleanupStart];
        var cleanup = source[cleanupStart..];

        Assert.DoesNotContain("catch (Exception) { }", observer, StringComparison.Ordinal);
        Assert.Contains("Dispose();", observer, StringComparison.Ordinal);
        Assert.Contains("throw;", observer, StringComparison.Ordinal);
        Assert.Contains("finally", cleanup, StringComparison.Ordinal);
        Assert.Contains("_stopping.Dispose();", cleanup, StringComparison.Ordinal);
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
