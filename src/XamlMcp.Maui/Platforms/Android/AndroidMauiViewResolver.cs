using Android.App;
using Android.OS;
using Android.Views;
using Microsoft.Maui;
using XamlMcp.Maui.Platform;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using AndroidView = Android.Views.View;
using AndroidWindow = Android.Views.Window;

namespace XamlMcp.Maui.Platforms.Android;

internal sealed record AndroidMauiViewOwner(
    Activity Activity,
    AndroidWindow Window,
    AndroidView DecorView);

/// <summary>Resolves one current MAUI handler to its attached Android view and activity window.</summary>
internal sealed class AndroidMauiViewResolver : IMauiPlatformViewResolver
{
    public ValueTask<MauiPlatformViewLease> ResolveAsync(
        IVisualTreeElement element,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(element);
        cancellationToken.ThrowIfCancellationRequested();
        var (logical, handler, platformView) = MauiHandlerResolution.RequirePlatformView<AndroidView>(
            element, "an Android View");
        var activity = AndroidMauiComposition.CurrentActivity
            ?? throw Unsupported("the MAUI application has no current Android activity");
        var window = activity.Window
            ?? throw Unsupported("the current Android activity has no window");
        var decor = window.DecorView
            ?? throw Unsupported("the current Android window has no decor view");
        if (!IsCurrent(logical, handler, platformView, activity, decor))
        {
            throw Unsupported("the MAUI platform view is detached from its current Android window");
        }
        var owner = new AndroidMauiViewOwner(activity, window, decor);
        return ValueTask.FromResult(new MauiPlatformViewLease(element, platformView, owner, () =>
            IsCurrent(logical, handler, platformView, activity, decor)));
    }

    private static bool IsCurrent(
        IElement logical,
        IElementHandler handler,
        AndroidView platformView,
        Activity activity,
        AndroidView decor)
        => AndroidMauiViewResolverPolicy.IsCurrent(
            logical,
            handler.VirtualView,
            platformView,
            handler.PlatformView,
            activity,
            AndroidMauiComposition.CurrentActivity,
            decor,
            activity.Window?.DecorView,
            platformView.IsAttachedToWindow
                && ReferenceEquals(platformView.RootView, decor.RootView),
            Looper.MainLooper?.IsCurrentThread == true);

    private static InspectorRpcException Unsupported(string message)
        => new(InspectorErrorCode.UnsupportedCapability, message);
}
