namespace XamlMcp.Driver;

/// Abstraction over Win32 top-level window enumeration, so DialogMatcher and DriverService tests
/// can run without real HWNDs.
public interface IWindowEnumerator
{
    /// All top-level HWNDs owned by the given pid.
    IReadOnlyList<TopLevelWindow> EnumerateTopLevel(int pid);

    /// Whether the HWND still refers to a live window.
    bool IsWindowAlive(nint hwnd);

    /// The pid owning the HWND, or 0 when the window is gone.
    int GetWindowPid(nint hwnd);

    /// The desktop work area (SPI_GETWORKAREA) in physical pixels.
    (int Left, int Top, int Right, int Bottom) GetWorkArea();
}
