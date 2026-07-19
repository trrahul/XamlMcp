using Microsoft.Maui;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using XamlMcp.Maui.Platform;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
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
        if (element is not IElement logical)
        {
            throw Unsupported("the MAUI logical node does not expose a handler");
        }
        var handler = logical.Handler
            ?? throw Unsupported("the MAUI logical node has no connected handler");
        if (!ReferenceEquals(handler.VirtualView, logical))
        {
            throw Unsupported("the MAUI handler belongs to a different virtual view");
        }
        if (handler.PlatformView is not FrameworkElement platformView)
        {
            throw Unsupported("the MAUI handler does not expose a WinUI FrameworkElement");
        }
        if (!platformView.DispatcherQueue.HasThreadAccess)
        {
            throw Unsupported("the operation is not running on the platform view's owning dispatcher");
        }
        var contextWindow = handler.MauiContext?.Services.GetService(typeof(Window)) as Window;
        var window = contextWindow ?? windows.FindOwner(platformView);
        if (!windows.IsCurrent(window, platformView))
        {
            throw Unsupported("the MAUI platform view is detached from its owning window");
        }
        if (!ReferenceEquals(window.DispatcherQueue, platformView.DispatcherQueue))
        {
            throw Unsupported("the MAUI platform view and window use different dispatchers");
        }
        nint hwnd;
        try { hwnd = Microsoft.Maui.Platform.WindowExtensions.GetWindowHandle(window); }
        catch (Exception) { throw Unsupported("the owning MAUI window has no HWND"); }
        if (hwnd == 0) { throw Unsupported("the owning MAUI window has no HWND"); }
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

    private static InspectorRpcException Unsupported(string message)
        => new(InspectorErrorCode.UnsupportedCapability, message);
}
