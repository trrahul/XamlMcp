using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;
using XamlMcp.Driver.Win32;

namespace XamlMcp.Driver.Uia;

/// <summary>FlaUI.UIA3 implementation; no FlaUI type escapes this file.</summary>
public sealed class FlaUiSurface : IUiaSurface
{
    private readonly UIA3Automation _automation = new();

    public IUiaNode? FromHwnd(nint hwnd)
    {
        try
        {
            var element = _automation.FromHandle(hwnd);
            return element is null ? null : new FlaUiNode(element);
        }
        catch (Exception)
        {
            // The window died between enumeration and resolution.
            return null;
        }
    }

    public void Dispose() => _automation.Dispose();

    private sealed class FlaUiNode(AutomationElement element) : IUiaNode
    {
        // Every read goes through ValueOrDefault: some elements do not support a property
        // and the convenience accessors throw PropertyNotSupportedException.
        public string ControlType => element.Properties.ControlType.ValueOrDefault.ToString();

        public string? AutomationId => element.Properties.AutomationId.ValueOrDefault;

        public string? ClassName => element.Properties.ClassName.ValueOrDefault;

        public bool IsPassword => element.Properties.IsPassword.ValueOrDefault;

        public bool SupportsInvoke => element.Patterns.Invoke.IsSupported;

        public bool SupportsValue => element.Patterns.Value.IsSupported;

        public bool SupportsWindowPattern => element.Patterns.Window.IsSupported;

        public IReadOnlyList<IUiaNode> Children
        {
            get
            {
                try
                {
                    return element.FindAllChildren().Select(IUiaNode (c) => new FlaUiNode(c)).ToList();
                }
                catch (Exception)
                {
                    return [];
                }
            }
        }

        public IReadOnlyList<IUiaNode> FindDescendants(
            string controlType, string? className, int maxDepth)
        {
            // Breadth-first over our own graceful reads rather than FlaUI conditions, so
            // matching semantics are identical to what the adapters and fakes see.
            var matches = new List<IUiaNode>();
            var frontier = new Queue<(IUiaNode Node, int Depth)>();
            foreach (var child in Children)
            {
                frontier.Enqueue((child, 1));
            }

            while (frontier.Count > 0)
            {
                var (node, depth) = frontier.Dequeue();
                if (node.ControlType == controlType
                    && (className is null || node.ClassName == className))
                {
                    matches.Add(node);
                }

                if (depth < maxDepth)
                {
                    foreach (var child in node.Children)
                    {
                        frontier.Enqueue((child, depth + 1));
                    }
                }
            }

            return matches;
        }

        public void Invoke() => element.Patterns.Invoke.Pattern.Invoke();

        public void SetValue(string value)
        {
            element.Patterns.Value.Pattern.SetValue(value);
            var hwnd = (nint)element.Properties.NativeWindowHandle.ValueOrDefault;
            if (hwnd != 0)
            {
                NativeMethods.NotifyEditChanged(hwnd);
            }
        }

        public string WindowState
        {
            get
            {
                if (!element.Patterns.Window.IsSupported)
                {
                    return "normal";
                }

                return element.Patterns.Window.Pattern.WindowVisualState.ValueOrDefault switch
                {
                    WindowVisualState.Minimized => "minimized",
                    WindowVisualState.Maximized => "maximized",
                    _ => "normal",
                };
            }
        }

        public bool CanMove
            => element.Patterns.Transform.IsSupported
                && element.Patterns.Transform.Pattern.CanMove.ValueOrDefault;

        public bool CanResize
            => element.Patterns.Transform.IsSupported
                && element.Patterns.Transform.Pattern.CanResize.ValueOrDefault;

        public void SetFocus() => element.Focus();

        public void Move(int x, int y) => RequireTransform().Move(x, y);

        public void Resize(int width, int height) => RequireTransform().Resize(width, height);

        public void CloseWindow()
        {
            if (!element.Patterns.Window.IsSupported)
            {
                throw new InvalidOperationException("window pattern unsupported");
            }

            element.Patterns.Window.Pattern.Close();
        }

        private FlaUI.Core.Patterns.ITransformPattern RequireTransform()
            => element.Patterns.Transform.IsSupported
                ? element.Patterns.Transform.Pattern
                : throw new InvalidOperationException("transform pattern unsupported");
    }
}
