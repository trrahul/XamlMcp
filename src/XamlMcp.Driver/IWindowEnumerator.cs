namespace XamlMcp.Driver;

public interface IWindowEnumerator
{
    /// All top-level HWNDs owned by the given pid.
    IReadOnlyList<TopLevelWindow> EnumerateTopLevel(int pid);

    bool IsWindowAlive(nint hwnd);

    /// The pid owning the HWND, or 0 when the window is gone.
    int GetWindowPid(nint hwnd);

    /// The desktop work area (SPI_GETWORKAREA) in physical pixels.
    (int Left, int Top, int Right, int Bottom) GetWorkArea();
}
