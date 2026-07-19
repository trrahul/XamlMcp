using Xunit;

namespace XamlMcp.Maui.Tests.Live;

public sealed class MauiDesktopFactAttribute : FactAttribute
{
    public MauiDesktopFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("XAMLMCP_MAUI_DESKTOP_TESTS") != "1")
        {
            Skip = "Set XAMLMCP_MAUI_DESKTOP_TESTS=1 to run the live Windows MAUI tests.";
        }
        else if (!OperatingSystem.IsWindows() || !Environment.UserInteractive)
        {
            Skip = "Live Windows MAUI tests require an interactive Windows desktop.";
        }
    }
}
