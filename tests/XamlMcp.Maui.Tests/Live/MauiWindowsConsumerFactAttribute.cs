using Xunit;

namespace XamlMcp.Maui.Tests.Live;

public sealed class MauiWindowsConsumerFactAttribute : FactAttribute
{
    public MauiWindowsConsumerFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("XAMLMCP_MAUI_WINDOWS_CONSUMER_EXE") is not { Length: > 0 })
        {
            Skip = "Set XAMLMCP_MAUI_WINDOWS_CONSUMER_EXE to a fresh package consumer executable.";
        }
        else if (!OperatingSystem.IsWindows() || !Environment.UserInteractive)
        {
            Skip = "The MAUI Windows package-consumer proof requires an interactive Windows desktop.";
        }
    }
}
