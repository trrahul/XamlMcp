using Avalonia;
using Avalonia.Media.Imaging;
using XamlMcp.Protocol;

namespace XamlMcp.Avalonia;

internal static class PngRender
{
    private const int MaxSidePixels = ResponseLimits.MaxSidePixels;
    private const int MaxTotalPixels = ResponseLimits.MaxTotalPixels;

    internal static bool TryGetRenderPixelSize(Size size, double scaling, out PixelSize pixelSize)
    {
        pixelSize = PixelSize.FromSize(size, scaling);
        return pixelSize.Width > 0 && pixelSize.Height > 0
            && pixelSize.Width <= MaxSidePixels && pixelSize.Height <= MaxSidePixels
            && (long)pixelSize.Width * pixelSize.Height <= MaxTotalPixels;
    }

    internal static RenderTargetBitmap RenderToPngBitmap(Visual visual, double scaling)
    {
        var pixelSize = PixelSize.FromSize(visual.Bounds.Size, scaling);
        var dpi = new Vector(96 * scaling, 96 * scaling);
        var rendered = new RenderTargetBitmap(pixelSize, dpi);
        rendered.Render(visual);
        return rendered;
    }

    // Bitmap.Save(Stream) is [Obsolete] on the 12.x line only; the Agent compiles against 11.3.18
    // where it is not, so no pragma is needed (the method still exists at 12.x runtime).
    internal static void SavePng(Bitmap bitmap, Stream stream) => bitmap.Save(stream);
}
