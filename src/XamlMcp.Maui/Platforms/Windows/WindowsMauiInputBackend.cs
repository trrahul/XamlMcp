using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using XamlMcp.Maui.Platform;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Windows.Input;
using Window = Microsoft.UI.Xaml.Window;
using Point = Windows.Foundation.Point;

namespace XamlMcp.Maui.Platforms.Windows;

/// <summary>Injects process-foreground raw mouse and keyboard records through Win32 SendInput.</summary>
internal sealed class WindowsMauiInputBackend(
    WindowsMauiWindowRegistry windows,
    WindowsMauiPlatformJournal journal) : IMauiInputBackend
{
    private readonly WindowsInputSender _sender = new();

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

        var origin = _sender.GetClientOrigin(hwnd);
        var scale = root.XamlRoot?.RasterizationScale ?? 0;
        if (!double.IsFinite(scale) || scale <= 0)
        {
            throw Invalid("the owning MAUI window has no valid rasterization scale");
        }

        WindowsInputTarget? inputTarget = null;
        var translated = request;
        if (element is not null)
        {
            var point = element.TransformToVisual(root).TransformPoint(new Point());
            inputTarget = new WindowsInputTarget(
                origin.X + point.X * scale,
                origin.Y + point.Y * scale,
                element.ActualWidth * scale,
                element.ActualHeight * scale);
        }
        if (request.X is { } x)
        {
            translated = translated with { X = origin.X + x * scale };
        }
        if (request.Y is { } y)
        {
            translated = translated with { Y = origin.Y + y * scale };
        }

        var plan = WindowsInputPlanner.Plan(
            translated,
            inputTarget,
            _sender.GetVirtualScreen());
        cancellationToken.ThrowIfCancellationRequested();
        _sender.EnsureForeground(hwnd);
        if (target is not null)
        {
            target.EnsureCurrent();
        }

        EnsureKeyboardTarget(element, request);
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

    internal static void EnsureKeyboardTarget(
        FrameworkElement? element,
        InputRequest request)
    {
        if (element is null || request.Kind is not ("key" or "type"))
        {
            return;
        }

        if (element.XamlRoot is not { } xamlRoot
            || element is not Control control
            || !control.Focus(FocusState.Programmatic)
            || !ReferenceEquals(FocusManager.GetFocusedElement(xamlRoot), element))
        {
            throw Cannot("the explicit MAUI keyboard target could not receive focus");
        }
    }

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);

    private static InspectorRpcException Unsupported(string message)
        => new(InspectorErrorCode.UnsupportedCapability, message);

    private static InspectorRpcException Cannot(string message)
        => new(InspectorErrorCode.CannotExecute, message);
}
