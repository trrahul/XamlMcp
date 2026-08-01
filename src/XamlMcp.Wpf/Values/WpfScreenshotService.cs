using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Media3D;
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
    private const int MaxMappedNodes = 10_000;

    /// <summary>Renders one snapshot node, or the first current root, as a bounded PNG.</summary>
    public ScreenshotResult Capture(ScreenshotRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var visual = Resolve(request);
        var (size, scaling, pixelWidth, pixelHeight) = WpfRenderMetrics.Measure(visual);
        if (!IsFinitePositive(size.Width) || !IsFinitePositive(size.Height))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                "node has no finite rendered bounds - is it visible and laid out?");
        }

        if (!IsFinitePositive(scaling))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                "node has no valid DPI scaling");
        }
        GuardPixelSize(pixelWidth, pixelHeight);
        var dpi = 96d * scaling;

        var background = ParseBackground(request.Background);
        long? snapshotId = null;
        IReadOnlyList<VisualMapEntryDto>? nodeMap = null;
        IReadOnlyList<CaptureGapDto>? gaps = null;
        if (request.IncludeNodeMap)
        {
            snapshotId = nodes.BeginSnapshot();
            (nodeMap, gaps) = CollectNodeMap(visual, snapshotId.Value, size);
        }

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
        var effectiveMaxBytes = Math.Min(request.MaxBytes, ResponseLimits.MaxBytes);
        if (data.Length > effectiveMaxBytes)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"screenshot is {data.Length} bytes, exceeding maxBytes {effectiveMaxBytes}");
        }

        return new ScreenshotResult(
            "png", pixelWidth, pixelHeight, scaling, data,
            snapshotId, nodeMap, gaps);
    }

    private (IReadOnlyList<VisualMapEntryDto> Map, IReadOnlyList<CaptureGapDto> Gaps)
        CollectNodeMap(Visual root, long snapshotId, Size size)
    {
        var map = new List<VisualMapEntryDto>();
        var gaps = new List<CaptureGapDto>();
        var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
        var rootBounds = new Rect(new Point(), size);

        Visit(root);
        return (map, gaps);

        void Visit(DependencyObject node)
        {
            if (!visited.Add(node)) return;
            if (visited.Count > MaxMappedNodes)
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.TooLarge,
                    $"screenshot node map exceeded {MaxMappedNodes} unique visuals");
            }

            var childCount = node is Visual or Visual3D
                ? VisualTreeHelper.GetChildrenCount(node)
                : 0;
            for (var index = childCount - 1; index >= 0; index--)
            {
                Visit(VisualTreeHelper.GetChild(node, index));
            }
            if (node is UIElement { IsVisible: false }) return;

            var reference = new NodeRef(snapshotId, nodes.Record(node));
            if (node is not Visual visual)
            {
                gaps.Add(new CaptureGapDto(reference, null, CaptureGapReason.Unrenderable));
                return;
            }
            var visualSize = node is UIElement element
                ? element.RenderSize
                : VisualTreeHelper.GetDescendantBounds(visual).Size;
            if (!IsFiniteNonnegative(visualSize.Width) || !IsFiniteNonnegative(visualSize.Height))
            {
                gaps.Add(new CaptureGapDto(reference, null, CaptureGapReason.Unrenderable));
                return;
            }
            RectDto? bounds;
            try
            {
                bounds = TryMapBounds(visual, visualSize, root, rootBounds);
            }
            catch (Exception)
            {
                gaps.Add(new CaptureGapDto(reference, null, CaptureGapReason.Untransformable));
                return;
            }

            if (bounds is null)
            {
                return;
            }

            map.Add(new VisualMapEntryDto(
                reference, node.GetType().Name, (node as FrameworkElement)?.Name, bounds));
            if (node is HwndHost)
            {
                gaps.Add(new CaptureGapDto(reference, bounds, CaptureGapReason.NativeSurface));
            }
        }
    }

    private static RectDto? TryMapBounds(Visual visual, Size size, Visual root, Rect rootBounds)
    {
        var localBounds = new Rect(new Point(), size);
        var transformed = ReferenceEquals(visual, root)
            ? localBounds
            : visual.TransformToAncestor(root).TransformBounds(localBounds);
        if (!new[] { transformed.X, transformed.Y, transformed.Width, transformed.Height }
            .All(double.IsFinite))
        {
            return null;
        }

        transformed.Intersect(rootBounds);
        return transformed.Width > 0 && transformed.Height > 0
            ? new RectDto(transformed.X, transformed.Y, transformed.Width, transformed.Height)
            : null;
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

    private static void GuardPixelSize(int width, int height)
    {
        if (width > ResponseLimits.MaxSidePixels || height > ResponseLimits.MaxSidePixels)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"screenshot dimensions exceed the {ResponseLimits.MaxSidePixels}px per-side cap");
        }
        var total = (long)width * height;
        if (total > ResponseLimits.MaxTotalPixels)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"screenshot exceeds the {ResponseLimits.MaxTotalPixels} pixel cap");
        }
    }

    private static bool IsFinitePositive(double value) => double.IsFinite(value) && value > 0;
    private static bool IsFiniteNonnegative(double value) => double.IsFinite(value) && value >= 0;
}
