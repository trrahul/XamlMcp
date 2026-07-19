using Xunit;

namespace XamlMcp.WinUI.Tests.Live;

public sealed class WinUiDesktopFactAttribute : FactAttribute
{
    public WinUiDesktopFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("XAMLMCP_DESKTOP_TESTS") != "1")
        {
            Skip = "Set XAMLMCP_DESKTOP_TESTS=1 on an interactive desktop to run WinUI Driver tests.";
        }
        else if (!Environment.UserInteractive)
        {
            Skip = "WinUI Driver tests require an interactive desktop session.";
        }
    }
}
