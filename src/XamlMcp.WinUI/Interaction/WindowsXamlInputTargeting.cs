using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Windows.Input;

namespace XamlMcp.Windows.Xaml;

internal static class WindowsXamlInputTargeting
{
    public static (InputRequest Request, WindowsInputTarget? Target) Translate(
        FrameworkElement root,
        FrameworkElement? element,
        WindowsInputPoint origin,
        InputRequest request)
    {
        var scale = root.XamlRoot?.RasterizationScale ?? 0;
        if (!double.IsFinite(scale) || scale <= 0)
        {
            throw Invalid("the owning Windows XAML window has no valid rasterization scale");
        }

        WindowsInputTarget? target = null;
        if (element is not null)
        {
            var point = element.TransformToVisual(root).TransformPoint(new global::Windows.Foundation.Point());
            target = new WindowsInputTarget(
                origin.X + point.X * scale,
                origin.Y + point.Y * scale,
                element.ActualWidth * scale,
                element.ActualHeight * scale);
        }

        return (request with
        {
            X = request.X is { } x ? origin.X + x * scale : null,
            Y = request.Y is { } y ? origin.Y + y * scale : null,
        }, target);
    }

    public static void FocusKeyboardTarget(FrameworkElement? element, InputRequest request)
    {
        if (element is null || request.Kind is not ("key" or "type"))
        {
            return;
        }

        if (element.XamlRoot is not { } xamlRoot
            || element is not Control control
            || !control.Focus(FocusState.Programmatic)
            || !IsTargetOrDescendant(FocusManager.GetFocusedElement(xamlRoot) as DependencyObject, element))
        {
            throw Cannot("the explicit Windows XAML keyboard target could not receive focus");
        }
    }

    private static bool IsTargetOrDescendant(DependencyObject? focused, FrameworkElement target)
    {
        for (var current = focused; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, target))
            {
                return true;
            }
        }

        return false;
    }

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);

    private static InspectorRpcException Cannot(string message)
        => new(InspectorErrorCode.CannotExecute, message);
}
