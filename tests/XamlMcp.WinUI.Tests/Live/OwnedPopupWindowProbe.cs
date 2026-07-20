using System.ComponentModel;
using System.Runtime.InteropServices;

namespace XamlMcp.WinUI.Tests.Live;

internal static class OwnedPopupWindowProbe
{
    private const uint GaRoot = 2;
    private const uint GwOwner = 4;

    public static nint FindVisibleOwnedPopup(int processId, nint owner)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        do
        {
            nint result = 0;
            _ = EnumWindows((window, parameter) =>
            {
                _ = parameter;
                _ = GetWindowThreadProcessId(window, out var candidateProcessId);
                if (window != owner
                    && candidateProcessId == (uint)processId
                    && IsWindowVisible(window)
                    && OwnerChainReaches(window, owner))
                {
                    result = window;
                    return false;
                }
                return true;
            }, 0);
            if (result != 0) return result;
            Thread.Sleep(50);
        } while (DateTime.UtcNow < deadline);
        throw new InvalidOperationException("No visible owned popup HWND appeared for the WinUI host.");
    }

    public static bool OwnerChainReaches(nint candidate, nint owner, int maxOwnerHops = 32)
    {
        var visited = new HashSet<nint>();
        var current = candidate;
        for (var hops = 0; hops <= maxOwnerHops; hops++)
        {
            if (current == 0 || !visited.Add(current)) return false;
            if (current == owner) return true;
            if (hops == maxOwnerHops) return false;
            current = GetWindow(current, GwOwner);
        }
        return false;
    }

    public static nint RootWindowFromCursor()
    {
        if (!GetCursorPos(out var point))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "GetCursorPos failed.");
        return GetAncestor(WindowFromPoint(point), GaRoot);
    }

    public static nint ForegroundRoot() => GetAncestor(GetForegroundWindow(), GaRoot);

    public static void MakeForeground(nint window)
    {
        _ = SetForegroundWindow(window);
        if (!SpinWait.SpinUntil(() => ForegroundRoot() == window, TimeSpan.FromSeconds(3)))
            throw new InvalidOperationException("The owned popup HWND did not become foreground.");
    }

    private delegate bool EnumWindowsCallback(nint window, nint parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsCallback callback, nint parameter);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint window, uint command);

    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint window, uint flags);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint window);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    private static extern nint WindowFromPoint(NativePoint point);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }
}
