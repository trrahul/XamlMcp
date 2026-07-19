using XamlMcp.Maui.Platforms.Android;
using Xunit;

namespace XamlMcp.Maui.Tests.Android;

public sealed class AndroidMauiViewResolverPolicyTests
{
    [Fact]
    public void Lease_Should_Require_The_Current_Handler_View_And_Attached_Owning_Decor()
    {
        var logical = new object();
        var platform = new object();
        var activity = new object();
        var decor = new object();

        Assert.True(AndroidMauiViewResolverPolicy.IsCurrent(
            logical, logical, platform, platform, activity, activity, decor, decor,
            attached: true, onMainThread: true));
        Assert.False(AndroidMauiViewResolverPolicy.IsCurrent(
            logical, new object(), platform, platform, activity, activity, decor, decor,
            attached: true, onMainThread: true));
        Assert.False(AndroidMauiViewResolverPolicy.IsCurrent(
            logical, logical, platform, new object(), activity, activity, decor, decor,
            attached: true, onMainThread: true));
        Assert.False(AndroidMauiViewResolverPolicy.IsCurrent(
            logical, logical, platform, platform, activity, new object(), decor, decor,
            attached: true, onMainThread: true));
        Assert.False(AndroidMauiViewResolverPolicy.IsCurrent(
            logical, logical, platform, platform, activity, activity, decor, decor,
            attached: false, onMainThread: true));
        Assert.False(AndroidMauiViewResolverPolicy.IsCurrent(
            logical, logical, platform, platform, activity, activity, decor, decor,
            attached: true, onMainThread: false));
    }
}
