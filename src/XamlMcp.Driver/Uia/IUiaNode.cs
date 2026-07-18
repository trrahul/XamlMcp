namespace XamlMcp.Driver.Uia;

/// <summary>One UIA element with graceful property reads (spike F9) and the patterns the driver uses.</summary>
public interface IUiaNode
{
    string ControlType { get; }
    string? AutomationId { get; }
    string? ClassName { get; }
    bool IsPassword { get; }
    bool SupportsInvoke { get; }
    bool SupportsValue { get; }
    bool SupportsWindowPattern { get; }

    IReadOnlyList<IUiaNode> Children { get; }

    /// <summary>All descendants matching the selector, shallowest first, within maxDepth levels.</summary>
    IReadOnlyList<IUiaNode> FindDescendants(string controlType, string? className, int maxDepth);

    void Invoke();
    void SetValue(string value);

    // Window-pattern surface for window-act; reads degrade gracefully, mutations throw
    // InvalidOperationException when the pattern is unsupported.
    string WindowState { get; }
    bool CanMove { get; }
    bool CanResize { get; }
    void SetFocus();
    void Move(int x, int y);
    void Resize(int width, int height);
    void CloseWindow();
}
