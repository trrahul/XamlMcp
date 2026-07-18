using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Values;

/// <summary>Renders one node, or the app root, to a PNG with an optional background fill and byte cap.</summary>
public sealed class ScreenshotService(NodeRegistry nodes, IRootsProvider roots)
{
    // Server-side resource ceilings, enforced before any RenderTargetBitmap allocation.
    // MaxSidePixels/MaxTotalPixels bound the pixel grid; ServerMaxBytes floors request.MaxBytes so a client can only lower the cap, never raise it.
    private const int MaxSidePixels = 8192;
    private const int MaxTotalPixels = 16_777_216;
    private const int ServerMaxBytes = 8 * 1024 * 1024;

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
        var pixelSize = PixelSize.FromSize(size, scaling);
        GuardPixelSize(pixelSize);
        var dpi = new Vector(96 * scaling, 96 * scaling);

        var effectiveMaxBytes = Math.Min(request.MaxBytes, ServerMaxBytes);

        using var rendered = new RenderTargetBitmap(pixelSize, dpi);
        rendered.Render(visual);

        // Bitmap.Save(Stream) is [Obsolete] on the 12.x line only; the Agent compiles against 11.3.18
        // where it is not, so no pragma is needed (the method still exists at 12.x runtime).
        using var stream = new MemoryStream();
        if (background is { } color)
        {
            // Render always clears the target first, so a background fill cannot precede Render on
            // the same bitmap - composite instead: fill a second bitmap, then draw the rendered content over it.
            using var composited = new RenderTargetBitmap(pixelSize, dpi);
            using (var ctx = composited.CreateDrawingContext(true))
            {
                // Fill/dest use the composited bitmap's own logical size, not the source `size` from
                // Bounds - PixelSize.FromSize rounds up, so a fractional-size visual would otherwise leave the rounded-up edge transparent.
                var destRect = new Rect(composited.Size);
                ctx.FillRectangle(new ImmutableSolidColorBrush(color), destRect);
                ctx.DrawImage(rendered, destRect);
            }

            composited.Save(stream);
        }
        else
        {
            rendered.Save(stream);
        }

        var bytes = stream.ToArray();
        if (bytes.Length > effectiveMaxBytes)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"screenshot is {bytes.Length} bytes, exceeding maxBytes {effectiveMaxBytes}");
        }

        return new ScreenshotResult("png", pixelSize.Width, pixelSize.Height, scaling, bytes);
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
        if (request.Ref is { } reference)
        {
            var node = nodes.Resolve(reference);

            if (request.MaxBytes <= 0)
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.InvalidQuery, $"maxBytes must be positive; got {request.MaxBytes}");
            }

            if (node is not Visual visual)
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.InvalidQuery, $"node {node.GetType().Name} is not a Visual");
            }

            return visual;
        }

        if (request.MaxBytes <= 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, $"maxBytes must be positive; got {request.MaxBytes}");
        }

        var appRoots = roots.GetRoots();
        if (appRoots.Count == 0)
        {
            throw new InspectorRpcException(InspectorErrorCode.InvalidQuery, "no root to capture");
        }

        return appRoots[0];
    }
}
