namespace XamlMcp.Windows.Input;

internal interface IWindowsInputNative
{
    bool TryGetClientOrigin(nint window, out WindowsInputPoint point);
    WindowsVirtualScreen GetVirtualScreen();
    nint ForegroundRoot();
    nint RootWindowFromPoint(int x, int y);
    uint WindowProcessId(nint window);
    nint OwnerWindow(nint window);
    void TryAcquireForeground(nint window);
    int Send(IReadOnlyList<WindowsInputRecord> records);
}

internal struct WindowsInputPoint
{
    public int X;
    public int Y;
}
