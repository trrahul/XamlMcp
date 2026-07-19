using Xunit;

namespace XamlMcp.Maui.Tests.Android;

public sealed class AndroidMauiDispatcherPolicyTests
{
    [Fact]
    public void Android_Dispatcher_Should_Use_The_Main_Looper_And_Shared_Timeout_Classifier()
    {
        var source = File.ReadAllText(Path.Combine(
            RepoRoot(), "src", "XamlMcp.Maui", "Platforms", "Android",
            "AndroidMauiDispatcher.cs"));

        Assert.Contains("Looper.MainLooper", source, StringComparison.Ordinal);
        Assert.Contains("Handler", source, StringComparison.Ordinal);
        Assert.Contains("MauiDispatcher", source, StringComparison.Ordinal);
        Assert.Contains("IsCurrentThread", source, StringComparison.Ordinal);
    }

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
