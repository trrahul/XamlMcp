namespace XamlMcp.Driver;

/// Abstraction over Win32 top-level window enumeration, so DialogMatcher and DriverService tests
/// can run without real HWNDs.
public interface IWindowEnumerator
{
    /// All top-level HWNDs owned by the given pid.
    IReadOnlyList<TopLevelWindow> EnumerateTopLevel(int pid);

    /// Whether the HWND still refers to a live window.
    bool IsWindowAlive(nint hwnd);
}
