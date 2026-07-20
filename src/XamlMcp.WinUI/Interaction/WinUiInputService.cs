using Microsoft.UI.Xaml;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Windows.Input;
using XamlMcp.Windows.Xaml;
using XamlMcp.WinUI.Nodes;
using XamlMcp.WinUI.Windows;

namespace XamlMcp.WinUI.Interaction;

/// <summary>Injects raw input guarded to a registered window or its owned popup.</summary>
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
        _sender = sender ?? new WindowsInputSender(_windows.IsRegisteredInputWindow);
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

        var translated = WindowsXamlInputTargeting.Translate(
            owner.Root, element, _sender.GetClientOrigin(owner.Hwnd), request);
        var plan = WindowsInputPlanner.Plan(
            translated.Request,
            translated.Target,
            _sender.GetVirtualScreen());
        cancellationToken.ThrowIfCancellationRequested();
        _sender.EnsureForeground(owner.Hwnd);
        WindowsXamlInputTargeting.FocusKeyboardTarget(element, request);
        _sender.Send(owner.Hwnd, plan, cancellationToken);

        return new InputResult(
            "raw",
            request.Kind,
            element?.GetType().Name,
            string.IsNullOrWhiteSpace(element?.Name) ? null : element.Name);
    }

    private static InspectorRpcException Unsupported(string message)
        => new(InspectorErrorCode.UnsupportedCapability, message);
}
