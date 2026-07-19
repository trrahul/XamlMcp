using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.UI;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Nodes;
using XamlMcp.WinUI.Values;

namespace XamlMcp.WinUI.Rendering;

/// <summary>Captures one live WinUI visual as a bounded PNG.</summary>
public sealed class WinUiScreenshotService(WinUiNodeRegistry nodes, WinUiPopupRegistry roots)
{
    /// <summary>Renders one snapshot node, or the first registered root, as PNG.</summary>
    public async Task<ScreenshotResult> CaptureAsync(
        ScreenshotRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.MaxBytes <= 0)
        {
            throw Invalid($"maxBytes must be positive; got {request.MaxBytes.ToString(CultureInfo.InvariantCulture)}");
        }
        var element = Resolve(request);
        if (element.Visibility == Visibility.Collapsed
            || !double.IsFinite(element.ActualWidth) || element.ActualWidth <= 0
            || !double.IsFinite(element.ActualHeight) || element.ActualHeight <= 0)
        {
            throw Invalid("node has no finite rendered bounds - is it visible and laid out?");
        }

        var scaling = element.XamlRoot?.RasterizationScale ?? 0;
        if (!double.IsFinite(scaling) || scaling <= 0)
        {
            throw Invalid("node has no valid rasterization scale");
        }
        var expectedWidth = Math.Ceiling(element.ActualWidth * scaling);
        var expectedHeight = Math.Ceiling(element.ActualHeight * scaling);
        GuardPixelSize(expectedWidth, expectedHeight);

        var target = new RenderTargetBitmap();
        try
        {
            await target.RenderAsync(element).AsTask(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            throw Invalid("WinUI could not render the requested live element");
        }
        var width = target.PixelWidth;
        var height = target.PixelHeight;
        if (width <= 0 || height <= 0)
        {
            throw Invalid("WinUI returned an empty render for the requested element");
        }
        GuardPixelSize(width, height);

        var buffer = await target.GetPixelsAsync().AsTask(cancellationToken);
        var pixels = new byte[checked((int)buffer.Length)];
        using (var reader = DataReader.FromBuffer(buffer))
        {
            reader.ReadBytes(pixels);
        }
        if (pixels.Length != checked(width * height * 4))
        {
            throw Invalid("WinUI returned an unexpected BGRA8 pixel buffer length");
        }

        if (request.Background is { } backgroundText)
        {
            Composite(pixels, ParseBackground(backgroundText));
        }
        var data = await EncodePngAsync(pixels, width, height, scaling, cancellationToken);
        var cap = Math.Min(request.MaxBytes, ResponseLimits.MaxBytes);
        if (data.Length > cap)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"screenshot is {data.Length.ToString(CultureInfo.InvariantCulture)} bytes, exceeding maxBytes {cap.ToString(CultureInfo.InvariantCulture)}");
        }
        return new ScreenshotResult("png", width, height, scaling, data);
    }

    private FrameworkElement Resolve(ScreenshotRequest request)
    {
        if (request.Ref is { } nodeRef)
        {
            return nodes.Resolve(nodeRef) as FrameworkElement
                ?? throw Invalid("the requested node is not a FrameworkElement");
        }
        var currentRoots = roots.GetRoots();
        return currentRoots.Count == 0
            ? throw Invalid("no root to capture")
            : currentRoots[0];
    }

    private static Color ParseBackground(string text)
    {
        try
        {
            return (Color)WinUiValueCodec.ConvertForSet(
                new ValueDto(ValueKind.Color, text, null, null, false),
                typeof(Color))!;
        }
        catch (Exception)
        {
            throw Invalid("background is not a valid #AARRGGBB or #RRGGBB color");
        }
    }

    private static void Composite(byte[] pixels, Color background)
    {
        var backgroundAlpha = background.A;
        var backgroundB = background.B * backgroundAlpha / 255;
        var backgroundG = background.G * backgroundAlpha / 255;
        var backgroundR = background.R * backgroundAlpha / 255;
        for (var index = 0; index < pixels.Length; index += 4)
        {
            var inverse = 255 - pixels[index + 3];
            pixels[index] = Clamp(pixels[index] + backgroundB * inverse / 255);
            pixels[index + 1] = Clamp(pixels[index + 1] + backgroundG * inverse / 255);
            pixels[index + 2] = Clamp(pixels[index + 2] + backgroundR * inverse / 255);
            pixels[index + 3] = Clamp(pixels[index + 3] + backgroundAlpha * inverse / 255);
        }
    }

    private static byte Clamp(int value) => (byte)Math.Clamp(value, 0, 255);

    private static async Task<byte[]> EncodePngAsync(
        byte[] pixels,
        int width,
        int height,
        double scaling,
        CancellationToken cancellationToken)
    {
        using var stream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream)
            .AsTask(cancellationToken);
        encoder.SetPixelData(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied,
            (uint)width,
            (uint)height,
            96d * scaling,
            96d * scaling,
            pixels);
        await encoder.FlushAsync().AsTask(cancellationToken);
        stream.Seek(0);
        using var reader = new DataReader(stream.GetInputStreamAt(0));
        await reader.LoadAsync((uint)stream.Size).AsTask(cancellationToken);
        var data = new byte[checked((int)stream.Size)];
        reader.ReadBytes(data);
        return data;
    }

    private static void GuardPixelSize(double width, double height)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height)
            || width > ResponseLimits.MaxSidePixels || height > ResponseLimits.MaxSidePixels)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"screenshot dimensions exceed the {ResponseLimits.MaxSidePixels}px per-side cap");
        }
        if (width * height > ResponseLimits.MaxTotalPixels)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"screenshot exceeds the {ResponseLimits.MaxTotalPixels} pixel cap");
        }
    }

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);
}
