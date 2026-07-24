using Xunit;

namespace XamlMcp.Tests.Live;

public sealed class AvaloniaPackageConsumerFactAttribute : FactAttribute
{
    public AvaloniaPackageConsumerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(
                Environment.GetEnvironmentVariable("XAMLMCP_AVALONIA_CONSUMER_DLL")))
        {
            Skip = "Run tests/AvaloniaAttachProbe/run-consumer-proof.ps1 with a local package feed.";
        }
    }
}
