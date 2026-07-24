using Xunit;

namespace XamlMcp.Wpf.Tests.Live;

public sealed class WpfPackageConsumerFactAttribute : FactAttribute
{
    public WpfPackageConsumerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(
                Environment.GetEnvironmentVariable("XAMLMCP_WPF_CONSUMER_DLL")))
        {
            Skip = "Run tests/WpfAttachProbe/run-consumer-proof.ps1 with a local package feed.";
        }
    }
}
