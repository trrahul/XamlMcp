using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.VisualTree;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Observation;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Values;

/// <summary>Renders one node, or the app root, to a PNG with an optional background fill and byte cap.</summary>
public sealed class ScreenshotService(
    NodeRegistry nodes,
    IRootsProvider roots,
    Func<Visual, double, RenderTargetBitmap>? renderer = null)
{
    private const int MaxMappedNodes = 10_000;
    // Ceilings enforced before any RenderTargetBitmap allocation (shared ResponseLimits).
    private const int MaxSidePixels = ResponseLimits.MaxSidePixels;
    private const int MaxTotalPixels = ResponseLimits.MaxTotalPixels;
    private const int ServerMaxBytes = ResponseLimits.MaxBytes;

    /// <summary>Executes one screenshot capture. UI thread only.</summary>
    /// <exception cref="InspectorRpcException">Invalid Ref/background/MaxBytes, or size exceeding the server cap.</exception>
    public ScreenshotResult Capture(ScreenshotRequest request)
    {
        var visual = ResolveVisual(request);

        var size = visual.Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, "node has no rendered bounds - is it visible and laid out?");
        }

        Color? background = null;
        if (request.Background is { } text)
        {
            if (!Color.TryParse(text, out var parsed))
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.InvalidQuery, $"background '{text}' is not a valid color");
            }

            background = parsed;
        }

        // TopLevel.RenderScaling, never IRenderRoot.RenderScaling - the latter moved off IRenderRoot
        // on 12.x (now behind an internal IPresentationSource); this route is identical on both lines.
        var scaling = TopLevel.GetTopLevel(visual)?.RenderScaling ?? 1.0;
        if (!PngRender.TryGetRenderPixelSize(size, scaling, out var pixelSize))
        {
            GuardPixelSize(pixelSize);
        }
        var dpi = new Vector(96 * scaling, 96 * scaling);

        var effectiveMaxBytes = Math.Min(request.MaxBytes, ServerMaxBytes);
        long? snapshotId = null;
        IReadOnlyList<VisualMapEntryDto>? nodeMap = null;
        IReadOnlyList<CaptureGapDto>? gaps = null;
        if (request.IncludeNodeMap)
        {
            snapshotId = nodes.BeginSnapshot();
            (nodeMap, gaps) = CollectNodeMap(visual, snapshotId.Value);
        }

        RenderTargetBitmap rendered;
        try
        {
            rendered = (renderer ?? PngRender.RenderToPngBitmap)(visual, scaling);
        }
        catch (Exception exception) when (request.IncludeNodeMap && exception is not OutOfMemoryException)
        {
            // Avalonia renders a visual subtree atomically. A descendant render failure does not
            // expose trustworthy partial pixels, so return a transparent fallback and mark the
            // whole capture root unrenderable rather than fabricating content.
            gaps = AddAtomicRenderGap(nodeMap!, gaps!, visual);
            rendered = new RenderTargetBitmap(pixelSize, dpi);
        }
        using (rendered)
        {
            return Encode(rendered);
        }

        ScreenshotResult Encode(RenderTargetBitmap renderedBitmap)
        {
            using var stream = new MemoryStream();
            if (background is { } color)
            {
                using var composited = new RenderTargetBitmap(pixelSize, dpi);
                using (var ctx = composited.CreateDrawingContext(true))
                {
                    var destRect = new Rect(composited.Size);
                    ctx.FillRectangle(new ImmutableSolidColorBrush(color), destRect);
                    ctx.DrawImage(renderedBitmap, destRect);
                }

                PngRender.SavePng(composited, stream);
            }
            else
            {
                PngRender.SavePng(renderedBitmap, stream);
            }

            var bytes = stream.ToArray();
            if (bytes.Length > effectiveMaxBytes)
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.TooLarge,
                    $"screenshot is {bytes.Length} bytes, exceeding maxBytes {effectiveMaxBytes}");
            }

            return new ScreenshotResult(
                "png", pixelSize.Width, pixelSize.Height, scaling, bytes,
                snapshotId, nodeMap, gaps);
        }
    }

    private static IReadOnlyList<CaptureGapDto> AddAtomicRenderGap(
        IReadOnlyList<VisualMapEntryDto> map,
        IReadOnlyList<CaptureGapDto> gaps,
        Visual root)
    {
        var rootEntry = map.LastOrDefault();
        return [.. gaps, new CaptureGapDto(
            rootEntry?.Reference,
            rootEntry?.Bounds ?? new RectDto(0, 0, root.Bounds.Width, root.Bounds.Height),
            CaptureGapReason.Unrenderable)];
    }

    private (IReadOnlyList<VisualMapEntryDto> Map, IReadOnlyList<CaptureGapDto> Gaps)
        CollectNodeMap(Visual root, long snapshotId)
    {
        var map = new List<VisualMapEntryDto>();
        var gaps = new List<CaptureGapDto>();
        var visited = new HashSet<Visual>(ReferenceEqualityComparer.Instance);
        var rootBounds = new Rect(0, 0, root.Bounds.Width, root.Bounds.Height);

        Visit(root);
        return (map, gaps);

        void Visit(Visual visual)
        {
            if (!visited.Add(visual)) return;
            if (visited.Count > MaxMappedNodes)
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.TooLarge,
                    $"screenshot node map exceeded {MaxMappedNodes} unique visuals");
            }

            var children = visual.GetVisualChildren().SortByZIndex().ToArray();
            foreach (var child in children) Visit(child);
            if (!visual.IsEffectivelyVisible) return;

            var reference = new NodeRef(snapshotId, nodes.Record(visual));
            if (!double.IsFinite(visual.Bounds.Width) || !double.IsFinite(visual.Bounds.Height)
                || visual.Bounds.Width < 0 || visual.Bounds.Height < 0)
            {
                gaps.Add(new CaptureGapDto(reference, null, CaptureGapReason.Unrenderable));
                return;
            }
            RectDto? bounds;
            try
            {
                bounds = TryMapBounds(visual, root, rootBounds);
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
                reference, visual.GetType().Name, (visual as StyledElement)?.Name, bounds));
            if (visual is NativeControlHost)
            {
                gaps.Add(new CaptureGapDto(reference, bounds, CaptureGapReason.NativeSurface));
            }
        }
    }

    private static RectDto? TryMapBounds(Visual visual, Visual root, Rect rootBounds)
    {
        var localBounds = new Rect(0, 0, visual.Bounds.Width, visual.Bounds.Height);
        var transformed = TransformBounds(localBounds, visual, root);
        var clipped = transformed.Intersect(rootBounds);

        for (var current = visual; current is not null; current = current.GetVisualParent())
        {
            if (current.ClipToBounds)
            {
                clipped = clipped.Intersect(TransformBounds(
                    new Rect(0, 0, current.Bounds.Width, current.Bounds.Height), current, root));
            }
            if (current.Clip is { } geometry)
            {
                clipped = clipped.Intersect(TransformBounds(geometry.Bounds, current, root));
            }
            if (ReferenceEquals(current, root)) break;
        }

        return clipped.Width > 0 && clipped.Height > 0
            ? new RectDto(clipped.X, clipped.Y, clipped.Width, clipped.Height)
            : null;
    }

    private static Rect TransformBounds(Rect bounds, Visual visual, Visual root)
    {
        if (ReferenceEquals(visual, root)) return bounds;
        var transform = visual.TransformToVisual(root)
            ?? throw new InvalidOperationException("visual is not transformable to root");
        var points = new[]
        {
            transform.Transform(bounds.TopLeft),
            transform.Transform(bounds.TopRight),
            transform.Transform(bounds.BottomLeft),
            transform.Transform(bounds.BottomRight),
        };
        var left = points.Min(point => point.X);
        var top = points.Min(point => point.Y);
        var right = points.Max(point => point.X);
        var bottom = points.Max(point => point.Y);
        var transformed = new Rect(left, top, right - left, bottom - top);

        if (!new[] { transformed.X, transformed.Y, transformed.Width, transformed.Height }
            .All(double.IsFinite))
        {
            throw new InvalidOperationException("visual has non-finite transformed bounds");
        }
        return transformed;
    }

    // Rejects an oversized target before any bitmap allocation.
    private static void GuardPixelSize(PixelSize pixelSize)
    {
        if (pixelSize.Width > MaxSidePixels || pixelSize.Height > MaxSidePixels)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"screenshot dimension {pixelSize.Width}x{pixelSize.Height} exceeds the {MaxSidePixels}px per-side cap");
        }

        var totalPixels = (long)pixelSize.Width * pixelSize.Height;
        if (totalPixels > MaxTotalPixels)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"screenshot is {totalPixels} pixels ({pixelSize.Width}x{pixelSize.Height}), exceeding the {MaxTotalPixels} pixel cap");
        }
    }

    // Null Ref -> first app root; given Ref -> resolve (staleness first) then require a Visual,
    // since RenderTargetBitmap.Render only accepts one. MaxBytes is checked after ref resolution so a stale Ref reports StaleSnapshot even when MaxBytes is also invalid.
    private Visual ResolveVisual(ScreenshotRequest request)
    {
        if (request.Target is { } target)
        {
            var visual = new CoordinateService(nodes, roots).ResolveTarget(target);
            RequirePositiveMaxBytes(request.MaxBytes);
            return visual;
        }

        if (request.Ref is { } reference)
        {
            var node = nodes.Resolve(reference);

            RequirePositiveMaxBytes(request.MaxBytes);

            if (node is not Visual visual)
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.InvalidQuery, $"node {node.GetType().Name} is not a Visual");
            }

            return visual;
        }

        RequirePositiveMaxBytes(request.MaxBytes);

        var appRoots = roots.GetRoots();
        if (appRoots.Count == 0)
        {
            throw new InspectorRpcException(InspectorErrorCode.InvalidQuery, "no root to capture");
        }

        return appRoots[0];
    }

    // Called per branch, not hoisted: a stale Ref must report StaleSnapshot/StaleNode even
    // when MaxBytes is also invalid.
    private static void RequirePositiveMaxBytes(int maxBytes)
    {
        if (maxBytes <= 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, $"maxBytes must be positive; got {maxBytes}");
        }
    }
}
