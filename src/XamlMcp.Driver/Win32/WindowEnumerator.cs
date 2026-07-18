namespace XamlMcp.Driver.Win32;

/// IWindowEnumerator over NativeMethods: EnumWindows filtered by GetWindowThreadProcessId == pid.
public sealed class WindowEnumerator : IWindowEnumerator
{
    public IReadOnlyList<TopLevelWindow> EnumerateTopLevel(int pid)
    {
        var hwnds = new List<nint>();
        NativeMethods.EnumWindows((hwnd, _) =>
        {
            hwnds.Add(hwnd);
            return true;
        });

        var result = new List<TopLevelWindow>();
        foreach (var hwnd in hwnds)
        {
            NativeMethods.GetWindowThreadProcessId(hwnd, out var windowPid);
            if (windowPid != (uint)pid) continue;

            var className = NativeMethods.GetClassName(hwnd);
            var isVisible = NativeMethods.IsWindowVisible(hwnd);
            var owner = NativeMethods.GetWindow(hwnd, NativeMethods.GW_OWNER);
            result.Add(new TopLevelWindow(hwnd, className, isVisible, owner));
        }

        return result;
    }

    public bool IsWindowAlive(nint hwnd) => NativeMethods.IsWindow(hwnd);

    public int GetWindowPid(nint hwnd)
    {
        NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        return (int)pid;
    }

    public (int Left, int Top, int Right, int Bottom) GetWorkArea()
    {
        var rect = default(NativeMethods.Rect);
        return NativeMethods.SystemParametersInfo(NativeMethods.SpiGetWorkArea, 0, ref rect, 0)
            ? (rect.Left, rect.Top, rect.Right, rect.Bottom)
            : (0, 0, int.MaxValue, int.MaxValue); // unbounded fallback rather than clamping to nothing
    }
}
