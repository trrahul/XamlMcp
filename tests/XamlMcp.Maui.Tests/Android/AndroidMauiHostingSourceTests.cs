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
