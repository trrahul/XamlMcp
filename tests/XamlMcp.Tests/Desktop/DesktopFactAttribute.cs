using Xunit;

namespace XamlMcp.Tests.Desktop;

/// <summary>Runs only on an interactive desktop with XAMLMCP_DESKTOP_TESTS=1; reports skipped otherwise.</summary>
public sealed class DesktopFactAttribute : FactAttribute
{
    public DesktopFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("XAMLMCP_DESKTOP_TESTS") != "1")
        {
            Skip = "Set XAMLMCP_DESKTOP_TESTS=1 on an interactive desktop to run driver live tests.";
        }
        else if (!Environment.UserInteractive)
        {
            Skip = "Driver live tests need an interactive desktop session.";
        }
    }
}
