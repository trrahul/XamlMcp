using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Windows.Input;
using XamlMcp.WinUI.Nodes;
using XamlMcp.WinUI.Windows;

namespace XamlMcp.WinUI.Interaction;

/// <summary>Injects exact-window guarded raw mouse and keyboard input into WinUI.</summary>
internal sealed class WinUiInputService
{
    private readonly WinUiNodeRegistry _nodes;
    private readonly WinUiWindowRegistry _windows;
    private readonly WindowsInputSender _sender;

    public WinUiInputService(
        WinUiNodeRegistry nodes,
        WinUiWindowRegistry windows,
        WindowsInputSender? sender = null)
    {
        _nodes = nodes ?? throw new ArgumentNullException(nameof(nodes));
        _windows = windows ?? throw new ArgumentNullException(nameof(windows));
        _sender = sender ?? new WindowsInputSender();
    }

    /// <summary>Validates, targets, and sends one raw input request on the owning UI thread.</summary>
    public InputResult Input(InputRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var element = request.Ref is { } nodeRef
            ? _nodes.Resolve<FrameworkElement>(nodeRef)
            : null;
        var owner = _windows.ResolveInputOwner(element);
        if (!owner.Root.DispatcherQueue.HasThreadAccess)
        {
            throw Unsupported("raw input is not running on the owning WinUI dispatcher");
        }

        var origin = _sender.GetClientOrigin(owner.Hwnd);
        var scale = owner.Root.XamlRoot?.RasterizationScale ?? 0;
        if (!double.IsFinite(scale) || scale <= 0)
        {
            throw Invalid("the owning WinUI window has no valid rasterization scale");
        }

        WindowsInputTarget? inputTarget = null;
        var translated = request;
        if (element is not null)
        {
            var point = element.TransformToVisual(owner.Root).TransformPoint(new Point());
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
        _sender.EnsureForeground(owner.Hwnd);
        EnsureKeyboardTarget(element, request);
        _sender.Send(owner.Hwnd, plan, cancellationToken);

        return new InputResult(
            "raw",
            request.Kind,
            element?.GetType().Name,
            string.IsNullOrWhiteSpace(element?.Name) ? null : element.Name);
    }

    internal static void EnsureKeyboardTarget(FrameworkElement? element, InputRequest request)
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
            throw Cannot("the explicit WinUI keyboard target could not receive focus");
        }
    }

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);

    private static InspectorRpcException Unsupported(string message)
        => new(InspectorErrorCode.UnsupportedCapability, message);

    private static InspectorRpcException Cannot(string message)
        => new(InspectorErrorCode.CannotExecute, message);
}
