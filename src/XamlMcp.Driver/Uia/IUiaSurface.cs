namespace XamlMcp.Driver.Uia;

/// <summary>Thin UIA entry point; the only seam between the driver and FlaUI.</summary>
public interface IUiaSurface : IDisposable
{
    /// <summary>Resolves an HWND to a UIA node, or null when the window no longer resolves.</summary>
    IUiaNode? FromHwnd(nint hwnd);
}
