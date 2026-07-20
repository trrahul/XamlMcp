using System.Runtime.Versioning;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Windows.Input;

/// <summary>Guards and sends one planned Windows raw-input sequence.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsInputSender
{
    private readonly IWindowsInputNative _native;
    private readonly Func<nint, bool> _isRegisteredWindow;

    public WindowsInputSender(Func<nint, bool> isRegisteredWindow)
        : this(WindowsInputNative.Instance, isRegisteredWindow)
    {
    }

    internal WindowsInputSender(
        IWindowsInputNative native,
        Func<nint, bool> isRegisteredWindow)
    {
        _native = native ?? throw new ArgumentNullException(nameof(native));
        _isRegisteredWindow = isRegisteredWindow
            ?? throw new ArgumentNullException(nameof(isRegisteredWindow));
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

        if (IsAcceptableWindow(window, _native.ForegroundRoot()))
        {
            return;
        }

        _native.TryAcquireForeground(window);
        var foreground = _native.ForegroundRoot();
        if (!IsAcceptableWindow(window, foreground))
        {
            throw Cannot("Windows did not grant foreground ownership to the target window or an owned popup");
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
            && !IsAcceptableWindow(ownerHwnd, _native.RootWindowFromPoint(
                checked((int)Math.Round(screenX)),
                checked((int)Math.Round(screenY)))))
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

    private bool IsAcceptableWindow(nint owner, nint candidate)
    {
        if (owner == 0 || candidate == 0)
        {
            return false;
        }

        var processId = _native.WindowProcessId(owner);
        if (processId == 0)
        {
            return false;
        }

        var visited = new HashSet<nint>();
        var current = candidate;
        for (var ownerHops = 0; ownerHops <= 32; ownerHops++)
        {
            if (!visited.Add(current) || _native.WindowProcessId(current) != processId)
            {
                return false;
            }

            if (current == owner)
            {
                return true;
            }

            if (_isRegisteredWindow(current))
            {
                return false;
            }

            if (ownerHops == 32)
            {
                return false;
            }

            current = _native.OwnerWindow(current);
            if (current == 0)
            {
                return false;
            }
        }

        return false;
    }

    private static InspectorRpcException Cannot(string message)
        => new(InspectorErrorCode.CannotExecute, message);
}
