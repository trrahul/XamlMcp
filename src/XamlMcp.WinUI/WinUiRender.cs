using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;
using XamlMcp.Protocol;

namespace XamlMcp.WinUI;

internal static class WinUiRender
{
    public static bool ExceedsPixelCaps(double width, double height)
        => width > ResponseLimits.MaxSidePixels
            || height > ResponseLimits.MaxSidePixels
            || width * height > ResponseLimits.MaxTotalPixels;

    public static async Task<byte[]> ReadBgra8Async(
        RenderTargetBitmap target,
        CancellationToken cancellationToken)
    {
        var buffer = await target.GetPixelsAsync().AsTask(cancellationToken);
        var pixels = new byte[checked((int)buffer.Length)];
        using var reader = DataReader.FromBuffer(buffer);
        reader.ReadBytes(pixels);
        return pixels;
    }
}
