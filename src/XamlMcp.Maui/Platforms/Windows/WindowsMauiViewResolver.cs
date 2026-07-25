using Microsoft.Maui;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using XamlMcp.Maui.Platform;
using Window = Microsoft.UI.Xaml.Window;

namespace XamlMcp.Maui.Platforms.Windows;

internal sealed record WindowsMauiViewOwner(
    Window Window,
    nint Hwnd,
    DispatcherQueue DispatcherQueue);

/// <summary>Resolves one current MAUI handler to its attached WinUI view for one operation.</summary>
internal sealed class WindowsMauiViewResolver(WindowsMauiWindowRegistry windows)
    : IMauiPlatformViewResolver
{
    public ValueTask<MauiPlatformViewLease> ResolveAsync(
        IVisualTreeElement element,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(element);
        cancellationToken.ThrowIfCancellationRequested();
        var (logical, handler, platformView) = MauiHandlerResolution.RequirePlatformView<FrameworkElement>(
            element, "a WinUI FrameworkElement");
        if (!platformView.DispatcherQueue.HasThreadAccess)
        {
            throw MauiHandlerResolution.Unsupported(
                "the operation is not running on the platform view's owning dispatcher");
        }
        var contextWindow = handler.MauiContext?.Services.GetService(typeof(Window)) as Window;
        var window = contextWindow ?? windows.FindOwner(platformView);
        if (!windows.IsCurrent(window, platformView))
        {
            throw MauiHandlerResolution.Unsupported("the MAUI platform view is detached from its owning window");
        }
        if (!ReferenceEquals(window.DispatcherQueue, platformView.DispatcherQueue))
        {
            throw MauiHandlerResolution.Unsupported("the MAUI platform view and window use different dispatchers");
        }
        var hwnd = WindowsMauiWindowRegistry.RequireHwnd(window, "the owning MAUI window");
        var owner = new WindowsMauiViewOwner(window, hwnd, window.DispatcherQueue);
        var lease = new MauiPlatformViewLease(element, platformView, owner, () =>
            ReferenceEquals(logical.Handler, handler)
            && ReferenceEquals(handler.VirtualView, logical)
            && ReferenceEquals(handler.PlatformView, platformView)
            && windows.IsCurrent(window, platformView)
            && ReferenceEquals(window.DispatcherQueue, platformView.DispatcherQueue));
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(lease);
    }
}
