using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.UI.Xaml;
using XamlMcp.Maui.Platform;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Windows.Input;
using XamlMcp.Windows.Xaml;
using Window = Microsoft.UI.Xaml.Window;

namespace XamlMcp.Maui.Platforms.Windows;

/// <summary>Injects raw input guarded to a registered window or its owned popup.</summary>
internal sealed class WindowsMauiInputBackend(
    WindowsMauiWindowRegistry windows,
    WindowsMauiPlatformJournal journal) : IMauiInputBackend
{
    private readonly WindowsInputSender _sender = new(windows.IsRegisteredInputWindow);

    public bool SupportsRaw => true;
    public string Mechanism => "raw";

    public Task<InputResult> SendAsync(
        MauiPlatformViewLease? target,
        InputRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var (window, hwnd, root, element) = Resolve(target);
        if (!root.DispatcherQueue.HasThreadAccess)
        {
            throw Unsupported("raw input is not running on the owning MAUI dispatcher");
        }
        if (target is not null)
        {
            target.EnsureCurrent();
        }

        var translated = WindowsXamlInputTargeting.Translate(
            root, element, _sender.GetClientOrigin(hwnd), request);
        var plan = WindowsInputPlanner.Plan(
            translated.Request,
            translated.Target,
            _sender.GetVirtualScreen());
        cancellationToken.ThrowIfCancellationRequested();
        _sender.EnsureForeground(hwnd);
        if (target is not null)
        {
            target.EnsureCurrent();
        }

        WindowsXamlInputTargeting.FocusKeyboardTarget(element, request);
        _sender.Send(hwnd, plan, cancellationToken);
        journal.Record("raw-input", "/windows/input");
        var logical = target?.LogicalElement;
        var name = logical is Element mauiElement ? mauiElement.AutomationId : null;
        _ = window;
        return Task.FromResult(new InputResult(
            Mechanism,
            request.Kind,
            logical?.GetType().Name,
            string.IsNullOrWhiteSpace(name) ? null : name));
    }

    private (Window Window, nint Hwnd, FrameworkElement Root, FrameworkElement? Element)
        Resolve(MauiPlatformViewLease? target)
    {
        if (target is not null)
        {
            target.EnsureCurrent();
            var owner = target.Owner as WindowsMauiViewOwner
                ?? throw Unsupported("the MAUI target has no Windows owner");
            var element = target.PlatformView as FrameworkElement
                ?? throw Unsupported("the MAUI target is not a WinUI FrameworkElement");
            var root = owner.Window.Content as FrameworkElement
                ?? throw Unsupported("the owning MAUI window has no root");
            return (owner.Window, owner.Hwnd, root, element);
        }

        var window = windows.PrimaryWindow();
        var rootElement = window.Content as FrameworkElement
            ?? throw Unsupported("the primary MAUI window has no root");
        nint hwnd;
        try
        {
            hwnd = Microsoft.Maui.Platform.WindowExtensions.GetWindowHandle(window);
        }
        catch (Exception)
        {
            throw Unsupported("the primary MAUI window has no HWND");
        }
        return (window, hwnd, rootElement, null);
    }

    private static InspectorRpcException Unsupported(string message)
        => new(InspectorErrorCode.UnsupportedCapability, message);
}
