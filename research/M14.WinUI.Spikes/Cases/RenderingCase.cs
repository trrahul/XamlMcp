using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace M14.WinUI.Spikes.Cases;

internal sealed class RenderingCase : ISpikeCase
{
    public string Id => "rendering";

    public async Task RunAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        var window = (MainWindow)context.Window;
        var rootCapture = await CaptureAsync(context.Root, cancellationToken);
        AssertCapture(rootCapture, "window root");

        var elementCapture = await CaptureAsync(window.RenderProbeElement, cancellationToken);
        AssertCapture(elementCapture, "element");
        var expectedWidth = (int)Math.Round(
            window.RenderProbeElement.ActualWidth * window.RenderProbeElement.XamlRoot.RasterizationScale);
        SpikeAssert.True(
            Math.Abs(elementCapture.Width - expectedWidth) <= 1,
            $"Element capture width {elementCapture.Width} did not reflect rasterization scale; expected {expectedWidth}.");
        SpikeAssert.True(
            elementCapture.Pixels.Any(pixel => pixel != 0),
            "Semi-transparent render probe produced only transparent pixels.");
        SpikeAssert.True(
            Pixels(elementCapture).Any(pixel => pixel.R is >= 100 and <= 160 && pixel.A is >= 100 and <= 160),
            "Semi-transparent red probe did not preserve premultiplied alpha.");

        var transparentProbe = new Border
        {
            Width = 24,
            Height = 24,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
        };
        ((Grid)context.Root).Children.Add(transparentProbe);
        try
        {
            await YieldToDispatcherAsync(context, cancellationToken);
            var transparentCapture = await CaptureAsync(transparentProbe, cancellationToken);
            AssertCapture(transparentCapture, "transparent element");
            SpikeAssert.True(
                Pixels(transparentCapture).All(pixel => pixel.A == 0),
                "Transparent element capture contained opaque background pixels.");
        }
        finally
        {
            ((Grid)context.Root).Children.Remove(transparentProbe);
        }

        var opaqueProbe = new Border
        {
            Width = 24,
            Height = 24,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Lime),
        };
        var popup = new Popup
        {
            XamlRoot = context.Root.XamlRoot,
            Child = opaqueProbe,
            IsOpen = true,
        };
        try
        {
            await YieldToDispatcherAsync(context, cancellationToken);
            var popupCapture = await CaptureAsync(opaqueProbe, cancellationToken);
            AssertCapture(popupCapture, "open popup child");
        }
        finally
        {
            popup.IsOpen = false;
        }

        var collapsedProbe = new Border
        {
            Width = 24,
            Height = 24,
            Visibility = Visibility.Collapsed,
        };
        ((Grid)context.Root).Children.Add(collapsedProbe);
        try
        {
            await YieldToDispatcherAsync(context, cancellationToken);
            var collapsed = await TryCaptureAsync(collapsedProbe, cancellationToken);
            SpikeAssert.True(
                !collapsed.Succeeded || collapsed.Capture is null ||
                collapsed.Capture.Width == 0 || collapsed.Capture.Height == 0,
                "Collapsed content unexpectedly produced a non-empty supported capture.");
        }
        finally
        {
            ((Grid)context.Root).Children.Remove(collapsedProbe);
        }

        var detached = new Border { Width = 24, Height = 24 };
        var detachedResult = await TryCaptureAsync(detached, cancellationToken);
        SpikeAssert.True(!detachedResult.Succeeded, "Detached content unexpectedly rendered successfully.");

        var png = await EncodePngAsync(elementCapture, cancellationToken);
        SpikeAssert.True(
            png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
            "Encoded capture did not have a PNG signature.");
        SpikeAssert.True(png.Length > 64, "Encoded PNG was implausibly small.");
        const int forcedByteCap = 16;
        SpikeAssert.True(png.Length > forcedByteCap, "Fixture did not exceed the forced screenshot byte cap.");
    }

    private static async Task<RenderCapture> CaptureAsync(UIElement element, CancellationToken cancellationToken)
    {
        var renderTarget = new RenderTargetBitmap();
        await renderTarget.RenderAsync(element).AsTask(cancellationToken);
        var buffer = await renderTarget.GetPixelsAsync().AsTask(cancellationToken);
        var pixels = new byte[checked((int)buffer.Length)];
        using (var reader = DataReader.FromBuffer(buffer))
        {
            reader.ReadBytes(pixels);
        }

        return new RenderCapture(renderTarget.PixelWidth, renderTarget.PixelHeight, pixels);
    }

    private static async Task<CaptureAttempt> TryCaptureAsync(UIElement element, CancellationToken cancellationToken)
    {
        try
        {
            return new CaptureAttempt(true, await CaptureAsync(element, cancellationToken), null);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            return new CaptureAttempt(false, null, error.GetType().Name);
        }
    }

    private static void AssertCapture(RenderCapture capture, string name)
    {
        SpikeAssert.True(capture.Width > 0, $"{name} capture has no width.");
        SpikeAssert.True(capture.Height > 0, $"{name} capture has no height.");
        SpikeAssert.True(
            capture.Pixels.Length == capture.Width * capture.Height * 4,
            $"{name} capture did not return BGRA8 pixels.");
    }

    private static IEnumerable<BgraPixel> Pixels(RenderCapture capture)
    {
        for (var index = 0; index < capture.Pixels.Length; index += 4)
        {
            yield return new BgraPixel(
                capture.Pixels[index],
                capture.Pixels[index + 1],
                capture.Pixels[index + 2],
                capture.Pixels[index + 3]);
        }
    }

    private static async Task<byte[]> EncodePngAsync(
        RenderCapture capture,
        CancellationToken cancellationToken)
    {
        using var stream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream).AsTask(cancellationToken);
        encoder.SetPixelData(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied,
            (uint)capture.Width,
            (uint)capture.Height,
            96,
            96,
            capture.Pixels);
        await encoder.FlushAsync().AsTask(cancellationToken);

        stream.Seek(0);
        using var reader = new DataReader(stream.GetInputStreamAt(0));
        await reader.LoadAsync((uint)stream.Size).AsTask(cancellationToken);
        var bytes = new byte[checked((int)stream.Size)];
        reader.ReadBytes(bytes);
        return bytes;
    }

    private static Task YieldToDispatcherAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        if (!context.Window.DispatcherQueue.TryEnqueue(() => completion.TrySetResult()))
        {
            throw new InvalidOperationException("DispatcherQueue rejected rendering synchronization work.");
        }

        return completion.Task;
    }

    private sealed record RenderCapture(int Width, int Height, byte[] Pixels);

    private sealed record CaptureAttempt(bool Succeeded, RenderCapture? Capture, string? ErrorType);

    private readonly record struct BgraPixel(byte B, byte G, byte R, byte A);
}
