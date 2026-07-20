using System.Runtime.Versioning;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Windows.Input;

/// <summary>Guards and sends one planned Windows raw-input sequence.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsInputSender
{
    private readonly IWindowsInputNative _native;

    public WindowsInputSender()
        : this(WindowsInputNative.Instance)
    {
    }

    internal WindowsInputSender(IWindowsInputNative native)
    {
        _native = native ?? throw new ArgumentNullException(nameof(native));
    }

    public WindowsInputPoint GetClientOrigin(nint window)
        => _native.TryGetClientOrigin(window, out var point)
            ? point
            : throw Cannot("the target window has no client-screen transform");

    public WindowsVirtualScreen GetVirtualScreen() => _native.GetVirtualScreen();

    public void EnsureForeground(nint window)
    {
        if (window == 0)
        {
            throw Cannot("the target window has no HWND");
        }

        if (_native.ForegroundRoot() == window)
        {
            return;
        }

        _native.TryAcquireForeground(window);
        if (_native.ForegroundRoot() != window)
        {
            throw Cannot("Windows did not grant foreground ownership to the target window");
        }
    }

    public void Send(
        nint ownerHwnd,
        WindowsInputPlan plan,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        cancellationToken.ThrowIfCancellationRequested();
        EnsureForeground(ownerHwnd);
        if (plan.ScreenX is { } screenX && plan.ScreenY is { } screenY
            && _native.RootWindowFromPoint(
                checked((int)Math.Round(screenX)),
                checked((int)Math.Round(screenY))) != ownerHwnd)
        {
            throw Cannot("another window covers the raw input destination");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var sent = _native.Send(plan.Records);
        if (sent != plan.Records.Count)
        {
            if (sent > 0)
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.OutcomeIndeterminate,
                    "Windows accepted only part of the raw input sequence; its outcome is indeterminate.");
            }

            throw Cannot("Windows rejected the raw input sequence");
        }

        if (cancellationToken.IsCancellationRequested)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.OutcomeIndeterminate,
                "Raw input was sent before cancellation; its outcome is indeterminate.");
        }
    }

    private static InspectorRpcException Cannot(string message)
        => new(InspectorErrorCode.CannotExecute, message);
}
