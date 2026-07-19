using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.UI;
using XamlMcp.Maui.Platform;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Color = Windows.UI.Color;
using Visibility = Microsoft.UI.Xaml.Visibility;

namespace XamlMcp.Maui.Platforms.Windows;

/// <summary>Captures an attached MAUI WinUI root or handler view as bounded PNG.</summary>
internal sealed class WindowsMauiScreenshotBackend(WindowsMauiWindowRegistry windows)
    : IMauiScreenshotBackend
{
    public async Task<ScreenshotResult> CaptureAsync(
        MauiPlatformViewLease? target,
        ScreenshotRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (request.MaxBytes <= 0)
        {
            throw Invalid("maxBytes must be positive");
        }
        FrameworkElement element;
        if (target is null)
        {
            element = windows.PrimaryWindow().Content as FrameworkElement
                ?? throw Invalid("the primary MAUI window has no renderable root");
        }
        else
        {
            target.EnsureCurrent();
            element = target.PlatformView as FrameworkElement
                ?? throw Invalid("the MAUI target is not a WinUI FrameworkElement");
        }
        if (!element.DispatcherQueue.HasThreadAccess)
        {
            throw Invalid("screenshot capture is not running on the owning dispatcher");
        }
        if (element.XamlRoot is null || element.Visibility == Visibility.Collapsed
            || !FinitePositive(element.ActualWidth) || !FinitePositive(element.ActualHeight))
        {
            throw Invalid("the requested MAUI node is detached, hidden, or has no rendered bounds");
        }
        var scaling = element.XamlRoot.RasterizationScale;
        if (!FinitePositive(scaling))
        {
            throw Invalid("the requested MAUI node has no valid rasterization scale");
        }
        GuardPixelSize(Math.Ceiling(element.ActualWidth * scaling),
            Math.Ceiling(element.ActualHeight * scaling));

        var bitmap = new RenderTargetBitmap();
        try
        {
            await bitmap.RenderAsync(element).AsTask(cancellationToken);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception)
        {
            throw Invalid("WinUI could not render this MAUI node; GPU or airspace content is unsupported");
        }
        if (target is not null) { target.EnsureCurrent(); }
        var width = bitmap.PixelWidth;
        var height = bitmap.PixelHeight;
        if (width <= 0 || height <= 0)
        {
            throw Invalid("WinUI returned an empty render for the requested MAUI node");
        }
        GuardPixelSize(width, height);
        var buffer = await bitmap.GetPixelsAsync().AsTask(cancellationToken);
        var pixels = new byte[checked((int)buffer.Length)];
        using (var reader = DataReader.FromBuffer(buffer))
        {
            reader.ReadBytes(pixels);
        }
        if (pixels.Length != checked(width * height * 4))
        {
            throw Invalid("WinUI returned an unexpected BGRA8 pixel buffer length");
        }
        if (request.Background is { } background)
        {
            Composite(pixels, ParseColor(background));
        }
        var png = await EncodeAsync(pixels, width, height, scaling, cancellationToken);
        var cap = Math.Min(request.MaxBytes, MauiResponseLimits.MaxBytes);
        if (png.Length > cap)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"MAUI screenshot is {png.Length.ToString(CultureInfo.InvariantCulture)} bytes, exceeding maxBytes {cap.ToString(CultureInfo.InvariantCulture)}");
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new ScreenshotResult("png", width, height, scaling, png);
    }

    private static async Task<byte[]> EncodeAsync(
        byte[] pixels,
        int width,
        int height,
        double scaling,
        CancellationToken cancellationToken)
    {
        using var stream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream)
            .AsTask(cancellationToken);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
            (uint)width, (uint)height, 96d * scaling, 96d * scaling, pixels);
        await encoder.FlushAsync().AsTask(cancellationToken);
        stream.Seek(0);
        using var reader = new DataReader(stream.GetInputStreamAt(0));
        await reader.LoadAsync((uint)stream.Size).AsTask(cancellationToken);
        var result = new byte[checked((int)stream.Size)];
        reader.ReadBytes(result);
        return result;
    }

    private static Color ParseColor(string text)
    {
        var hex = text.StartsWith('#') ? text[1..] : string.Empty;
        if (hex.Length is not (6 or 8)
            || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
        {
            throw Invalid("background must be #RRGGBB or #AARRGGBB");
        }
        return hex.Length == 6
            ? Color.FromArgb(255, (byte)(value >> 16), (byte)(value >> 8), (byte)value)
            : Color.FromArgb((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }

    private static void Composite(byte[] pixels, Color background)
    {
        var backgroundB = background.B * background.A / 255;
        var backgroundG = background.G * background.A / 255;
        var backgroundR = background.R * background.A / 255;
        for (var index = 0; index < pixels.Length; index += 4)
        {
            var inverse = 255 - pixels[index + 3];
            pixels[index] = Clamp(pixels[index] + backgroundB * inverse / 255);
            pixels[index + 1] = Clamp(pixels[index + 1] + backgroundG * inverse / 255);
            pixels[index + 2] = Clamp(pixels[index + 2] + backgroundR * inverse / 255);
            pixels[index + 3] = Clamp(pixels[index + 3] + background.A * inverse / 255);
        }
    }

    private static byte Clamp(int value) => (byte)Math.Clamp(value, 0, 255);
    private static bool FinitePositive(double value) => double.IsFinite(value) && value > 0;

    private static void GuardPixelSize(double width, double height)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height)
            || width > MauiResponseLimits.MaxSidePixels || height > MauiResponseLimits.MaxSidePixels)
        {
            throw new InspectorRpcException(InspectorErrorCode.TooLarge,
                $"MAUI screenshot dimensions exceed the {MauiResponseLimits.MaxSidePixels}px per-side cap");
        }
        if (width * height > MauiResponseLimits.MaxTotalPixels)
        {
            throw new InspectorRpcException(InspectorErrorCode.TooLarge,
                $"MAUI screenshot exceeds the {MauiResponseLimits.MaxTotalPixels} pixel cap");
        }
    }

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);
}
