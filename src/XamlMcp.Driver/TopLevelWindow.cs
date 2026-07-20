namespace XamlMcp.Driver;

/// A top-level window's state at one point in time.
public readonly record struct TopLevelWindow(nint Hwnd, string ClassName, bool IsVisible, nint Owner);
