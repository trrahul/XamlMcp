namespace XamlMcp.Driver;

/// A single top-level window snapshot used for baseline-delta dialog detection.
public readonly record struct TopLevelWindow(nint Hwnd, string ClassName, bool IsVisible, nint Owner);
