using Xunit;

namespace XamlMcp.WinUI.Tests.Live;

public sealed class WinUiConsumerFactAttribute : FactAttribute
{
    public WinUiConsumerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("XAMLMCP_WINUI_CONSUMER_EXE")))
        {
            Skip = "Run tests/WinUiAttachProbe/run-consumer-proof.ps1 to build the clean package consumer.";
        }
    }
}
