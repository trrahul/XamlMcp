using Microsoft.Maui;
using Microsoft.UI.Xaml;
using XamlMcp.Protocol;

namespace XamlMcp.Maui.Observation;

internal static class MauiPlatformCoordinateBoundsProvider
{
    public static bool TryGetScaling(IVisualTreeElement root, out double scaling)
    {
        scaling = default;
        if (root is not IElement rootElement
            || rootElement.Handler?.PlatformView is not FrameworkElement nativeRoot
            || nativeRoot.XamlRoot is not { } xamlRoot
            || !double.IsFinite(xamlRoot.RasterizationScale)
            || xamlRoot.RasterizationScale <= 0)
        {
            return false;
        }
        scaling = xamlRoot.RasterizationScale;
        return true;
    }

    public static bool TryGetBounds(
        IVisualTreeElement node,
        IVisualTreeElement root,
        out RectDto bounds)
    {
        bounds = default!;
        if (node is not IElement nodeElement || root is not IElement rootElement
            || nodeElement.Handler?.PlatformView is not FrameworkElement nativeNode
            || rootElement.Handler?.PlatformView is not FrameworkElement nativeRoot
            || !FiniteSize(nativeNode.ActualWidth, nativeNode.ActualHeight))
        {
            return false;
        }

        try
        {
            var rect = nativeNode.TransformToVisual(nativeRoot).TransformBounds(
                new global::Windows.Foundation.Rect(
                    0, 0, nativeNode.ActualWidth, nativeNode.ActualHeight));
            if (!new[] { rect.X, rect.Y, rect.Width, rect.Height }.All(double.IsFinite))
            {
                return false;
            }
            bounds = new RectDto(rect.X, rect.Y, rect.Width, rect.Height);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool FiniteSize(double width, double height)
        => double.IsFinite(width) && width >= 0
            && double.IsFinite(height) && height >= 0;
}
