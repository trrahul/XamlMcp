namespace XamlMcp.Maui.Platforms.Android;

/// <summary>SDK-free identity and attachment rules for short-lived Android platform-view leases.</summary>
internal static class AndroidMauiViewResolverPolicy
{
    public static bool IsCurrent(
        object logical,
        object? handlerVirtualView,
        object platformView,
        object? handlerPlatformView,
        object ownerActivity,
        object? currentActivity,
        object decorView,
        object? currentDecorView,
        bool attached,
        bool onMainThread)
        => ReferenceEquals(logical, handlerVirtualView)
            && ReferenceEquals(platformView, handlerPlatformView)
            && ReferenceEquals(ownerActivity, currentActivity)
            && ReferenceEquals(decorView, currentDecorView)
            && attached
            && onMainThread;
}
