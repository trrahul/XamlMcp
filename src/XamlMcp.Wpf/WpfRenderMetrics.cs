using System.Windows;
using System.Windows.Media;
using XamlMcp.Protocol;

namespace XamlMcp.Wpf;

internal static class WpfRenderMetrics
{
    internal static (Size LogicalSize, double Scaling, int PixelWidth, int PixelHeight) Measure(Visual visual)
    {
        var logicalSize = visual switch
        {
            FrameworkElement element => element.RenderSize,
            _ => VisualTreeHelper.GetContentBounds(visual).Size,
        };
        var scaling = VisualTreeHelper.GetDpi(visual).DpiScaleX;
        var pixelWidth = (int)Math.Ceiling(logicalSize.Width * scaling);
        var pixelHeight = (int)Math.Ceiling(logicalSize.Height * scaling);
        return (logicalSize, scaling, pixelWidth, pixelHeight);
    }

    internal static bool ExceedsPixelCaps(int width, int height)
        => width > ResponseLimits.MaxSidePixels || height > ResponseLimits.MaxSidePixels
            || (long)width * height > ResponseLimits.MaxTotalPixels;
}
