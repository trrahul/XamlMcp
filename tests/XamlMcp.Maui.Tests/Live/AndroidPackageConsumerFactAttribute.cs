using Xunit;

namespace XamlMcp.Maui.Tests.Live;

public sealed class AndroidPackageConsumerFactAttribute : FactAttribute
{
    public AndroidPackageConsumerFactAttribute()
    {
        Skip = AndroidLivePrerequisites.GetSkipReason(requirePhysical: false);
        if (Skip is null
            && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(
                "XAMLMCP_MAUI_ANDROID_CONSUMER_PACKAGE")))
        {
            Skip = "Set XAMLMCP_MAUI_ANDROID_CONSUMER_PACKAGE to an installed fresh package consumer.";
        }
    }
}
