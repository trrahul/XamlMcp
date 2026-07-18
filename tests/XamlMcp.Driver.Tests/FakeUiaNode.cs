using XamlMcp.Driver.Uia;

namespace XamlMcp.Driver.Tests;

/// Test double for IUiaNode: settable properties, a mutable child list, and access-tracking
/// (Invoked count, SetValue calls) so adapter tests can assert both outcomes and read discipline.
public sealed class FakeUiaNode : IUiaNode
{
    public string ControlType { get; set; } = "Pane";
    public string? AutomationId { get; set; }
    public bool IsPassword { get; set; }
    public bool SupportsInvoke { get; set; } = true;
    public bool SupportsValue { get; set; } = true;
    public bool SupportsWindowPattern { get; set; }

    public List<FakeUiaNode> ChildNodes { get; } = [];
    IReadOnlyList<IUiaNode> IUiaNode.Children => ChildNodes;

    public int InvokedCount { get; private set; }
    public List<string> SetValues { get; } = [];

    /// When true, reading ClassName throws — proves a caller never touched it (spike F9: Describe
    /// must classify/count without reading ClassName off arbitrary children, e.g. list items).
    public bool ThrowOnClassNameAccess { get; set; }

    private string? _className;

    public string? ClassName
    {
        get => ThrowOnClassNameAccess
            ? throw new InvalidOperationException("ClassName should not have been read for this node.")
            : _className;
        set => _className = value;
    }

    public IUiaNode? FindDescendant(string controlType, string? className, string? automationId, int maxDepth)
        => FindDescendantCore(this, controlType, className, automationId, maxDepth);

    private static IUiaNode? FindDescendantCore(
        FakeUiaNode node, string controlType, string? className, string? automationId, int depth)
    {
        if (depth < 0) return null;

        foreach (var child in node.ChildNodes)
        {
            if (child.ControlType == controlType
                && (className is null || child.ClassName == className)
                && (automationId is null || child.AutomationId == automationId))
            {
                return child;
            }
        }

        foreach (var child in node.ChildNodes)
        {
            var found = FindDescendantCore(child, controlType, className, automationId, depth - 1);
            if (found is not null) return found;
        }

        return null;
    }

    public void Invoke() => InvokedCount++;

    public void SetValue(string value) => SetValues.Add(value);

    public string WindowState { get; set; } = "normal";
    public bool CanMove { get; set; }
    public bool CanResize { get; set; }

    /// When true, window mutations throw like a pattern-unsupported UIA element does.
    public bool ThrowOnWindowOps { get; set; }

    public int FocusCount { get; private set; }
    public List<(int X, int Y)> Moves { get; } = [];
    public List<(int Width, int Height)> Resizes { get; } = [];
    public int CloseCount { get; private set; }

    public void SetFocus()
    {
        RequireWindowOps();
        FocusCount++;
    }

    public void Move(int x, int y)
    {
        RequireWindowOps();
        Moves.Add((x, y));
    }

    public void Resize(int width, int height)
    {
        RequireWindowOps();
        Resizes.Add((width, height));
    }

    public void CloseWindow()
    {
        RequireWindowOps();
        CloseCount++;
    }

    private void RequireWindowOps()
    {
        if (ThrowOnWindowOps)
        {
            throw new InvalidOperationException("window pattern unsupported");
        }
    }
}
