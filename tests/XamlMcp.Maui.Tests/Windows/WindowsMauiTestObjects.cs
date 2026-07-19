using Microsoft.Maui;
using Microsoft.UI.Xaml;
using XamlMcp.Maui.Platform;
using XamlMcp.Maui.Platforms.Windows;

namespace XamlMcp.Maui.Tests.Windows;

internal sealed class TestElementHandler(
    IElement? virtualView,
    object? platformView,
    IMauiContext? context = null) : IElementHandler
{
    public object? PlatformView { get; set; } = platformView;
    public IElement? VirtualView { get; set; } = virtualView;
    public IMauiContext? MauiContext { get; private set; } = context;
    public void SetMauiContext(IMauiContext mauiContext) => MauiContext = mauiContext;
    public void SetVirtualView(IElement view) => VirtualView = view;
    public void UpdateValue(string property) { }
    public void Invoke(string command, object? args = null) { }
    public void DisconnectHandler() { PlatformView = null; VirtualView = null; }
}

internal sealed class TestLogicalElement : IElement, IVisualTreeElement
{
    public IElementHandler? Handler { get; set; }
    public IElement? Parent => null;
    public IReadOnlyList<IVisualTreeElement> GetVisualChildren() => [];
    public IVisualTreeElement? GetVisualParent() => null;
}

internal static class WindowsMauiTestObjects
{
    public static (TestLogicalElement Logical, TestElementHandler Handler, MauiPlatformViewLease Lease)
        Lease(FrameworkElement platform, Window window)
    {
        var logical = new TestLogicalElement();
        var handler = new TestElementHandler(logical, platform);
        logical.Handler = handler;
        var owner = new WindowsMauiViewOwner(
            window,
            Microsoft.Maui.Platform.WindowExtensions.GetWindowHandle(window),
            window.DispatcherQueue);
        var lease = new MauiPlatformViewLease(logical, platform, owner, () =>
            ReferenceEquals(logical.Handler, handler)
            && ReferenceEquals(handler.VirtualView, logical)
            && ReferenceEquals(handler.PlatformView, platform)
            && platform.XamlRoot is not null);
        return (logical, handler, lease);
    }
}
