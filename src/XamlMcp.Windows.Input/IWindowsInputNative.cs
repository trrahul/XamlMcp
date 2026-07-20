namespace XamlMcp.Windows.Input;

internal interface IWindowsInputNative
{
    bool TryGetClientOrigin(nint window, out WindowsInputPoint point);
    WindowsVirtualScreen GetVirtualScreen();
    bool OwnsForegroundProcess();
    void TryAcquireForeground(nint window);
    int Send(IReadOnlyList<WindowsInputRecord> records);
}

internal struct WindowsInputPoint
{
    public int X;
    public int Y;
}
