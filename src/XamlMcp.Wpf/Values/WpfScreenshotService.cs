using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Nodes;

namespace XamlMcp.Wpf.Values;

/// <summary>
/// Captures one WPF visual. Separate popup HWNDs and native child HWND content require their own
/// root capture and are never silently composited into the requested visual.
/// </summary>
public sealed class WpfScreenshotService(WpfNodeRegistry nodes, IWpfRootsProvider roots)
{
    private const int MaxBytes = 8 * 1024 * 1024;
    private const int MaxSidePixels = 8192;
    private const int MaxTotalPixels = 16_777_216;

    /// <summary>Renders one snapshot node, or the first current root, as a bounded PNG.</summary>
    public ScreenshotResult Capture(ScreenshotRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var visual = Resolve(request);
        var size = visual switch
        {
            FrameworkElement element => element.RenderSize,
            _ => VisualTreeHelper.GetContentBounds(visual).Size,
        };
        if (!IsFinitePositive(size.Width) || !IsFinitePositive(size.Height))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                "node has no finite rendered bounds - is it visible and laid out?");
        }

        var scaling = VisualTreeHelper.GetDpi(visual).DpiScaleX;
        if (!IsFinitePositive(scaling))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                "node has no valid DPI scaling");
        }
        var scaledWidth = Math.Ceiling(size.Width * scaling);
        var scaledHeight = Math.Ceiling(size.Height * scaling);
        GuardPixelSize(scaledWidth, scaledHeight);
        var pixelWidth = checked((int)scaledWidth);
        var pixelHeight = checked((int)scaledHeight);
        var dpi = 96d * scaling;

        var background = ParseBackground(request.Background);
        var rendered = new RenderTargetBitmap(
            pixelWidth,
            pixelHeight,
            dpi,
            dpi,
            PixelFormats.Pbgra32);
        rendered.Render(visual);

        BitmapSource encodedSource = rendered;
        if (background is { } color)
        {
            var composition = new DrawingVisual();
            using (var drawing = composition.RenderOpen())
            {
                var bounds = new Rect(0, 0, size.Width, size.Height);
                drawing.DrawRectangle(new SolidColorBrush(color), null, bounds);
                drawing.DrawImage(rendered, bounds);
            }
            var composited = new RenderTargetBitmap(
                pixelWidth,
                pixelHeight,
                dpi,
                dpi,
                PixelFormats.Pbgra32);
            composited.Render(composition);
            encodedSource = composited;
        }

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(encodedSource));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        var data = stream.ToArray();
        var effectiveMaxBytes = Math.Min(request.MaxBytes, MaxBytes);
        if (data.Length > effectiveMaxBytes)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"screenshot is {data.Length} bytes, exceeding maxBytes {effectiveMaxBytes}");
        }

        return new ScreenshotResult("png", pixelWidth, pixelHeight, scaling, data);
    }

    private Visual Resolve(ScreenshotRequest request)
    {
        if (request.Ref is { } nodeRef)
        {
            var node = nodes.Resolve(nodeRef);
            RequirePositiveMaxBytes(request.MaxBytes);
            return node as Visual
                ?? throw new InspectorRpcException(
                    InspectorErrorCode.InvalidQuery,
                    $"node {node.GetType().Name} is not a Visual");
        }

        RequirePositiveMaxBytes(request.MaxBytes);
        var currentRoots = roots.GetRoots();
        if (currentRoots.Count == 0)
        {
            throw new InspectorRpcException(InspectorErrorCode.InvalidQuery, "no root to capture");
        }
        return currentRoots[0] as Visual
            ?? throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"root {currentRoots[0].GetType().Name} is not a Visual");
    }

    private static Color? ParseBackground(string? text)
    {
        if (text is null)
        {
            return null;
        }
        try
        {
            var converter = TypeDescriptor.GetConverter(typeof(Color));
            if (converter.ConvertFromInvariantString(text) is Color color)
            {
                return color;
            }
        }
        catch (Exception)
        {
            // Translate converter details to the bounded wire error below.
        }
        throw new InspectorRpcException(
            InspectorErrorCode.InvalidQuery,
            $"background is not a valid invariant {nameof(Color)}");
    }

    private static void RequirePositiveMaxBytes(int maxBytes)
    {
        if (maxBytes <= 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"maxBytes must be positive; got {maxBytes.ToString(CultureInfo.InvariantCulture)}");
        }
    }

    private static void GuardPixelSize(double width, double height)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height)
            || width > MaxSidePixels || height > MaxSidePixels)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"screenshot dimensions exceed the {MaxSidePixels}px per-side cap");
        }
        var total = width * height;
        if (total > MaxTotalPixels)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"screenshot exceeds the {MaxTotalPixels} pixel cap");
        }
    }

    private static bool IsFinitePositive(double value) => double.IsFinite(value) && value > 0;
}
