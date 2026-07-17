using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using AvaloniaAiInspector.Agent.Nodes;
using AvaloniaAiInspector.Protocol;
using AvaloniaAiInspector.Protocol.JsonRpc;

namespace AvaloniaAiInspector.Agent.Values;

/// <summary>§8.4: renders one node (or the first app root) to a PNG via
/// <see cref="RenderTargetBitmap"/>, with an optional background fill and a byte-size cap.</summary>
public sealed class ScreenshotService(NodeRegistry nodes, IRootsProvider roots)
{
    // Server-side resource ceilings, enforced before any RenderTargetBitmap allocation
    // (design §4 bounded responses: the server never lets a request - however large a MaxBytes
    // it names - smuggle an oversized allocation past it). MaxSidePixels/MaxTotalPixels bound the
    // pixel grid itself; ServerMaxBytes is the floor under request.MaxBytes, so a client can only
    // lower the encoded-size cap, never raise it past what the server allows.
    private const int MaxSidePixels = 8192;
    private const int MaxTotalPixels = 16_777_216;
    private const int ServerMaxBytes = 8 * 1024 * 1024;

    /// <summary>Executes one screenshot capture. UI thread only.</summary>
    /// <exception cref="InspectorRpcException">
    /// Staleness codes from <see cref="NodeRegistry.Resolve"/> when <c>request.Ref</c> is given;
    /// <see cref="InspectorErrorCode.InvalidQuery"/> if the resolved node is not a <see cref="Visual"/>,
    /// there is no root to fall back to when <c>request.Ref</c> is null, the target has empty
    /// bounds, <c>request.Background</c> does not parse, or <c>request.MaxBytes</c> is
    /// non-positive; <see cref="InspectorErrorCode.TooLarge"/> if the target's pixel dimensions
    /// exceed the server ceiling or the encoded PNG exceeds the effective byte cap (the lesser of
    /// <c>request.MaxBytes</c> and the server ceiling).
    /// </exception>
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

        // TopLevel.RenderScaling, never IRenderRoot.RenderScaling - the latter moved off
        // IRenderRoot on 12.x (now behind an internal IPresentationSource); this route is
        // identical on both lines (design §8.4 DPI note).
        var scaling = TopLevel.GetTopLevel(visual)?.RenderScaling ?? 1.0;
        var pixelSize = PixelSize.FromSize(size, scaling);
        GuardPixelSize(pixelSize);
        var dpi = new Vector(96 * scaling, 96 * scaling);

        var effectiveMaxBytes = Math.Min(request.MaxBytes, ServerMaxBytes);

        using var rendered = new RenderTargetBitmap(pixelSize, dpi);
        rendered.Render(visual);

        // Bitmap.Save(Stream) is [Obsolete] on the 12.x line only; the Agent compiles against
        // 11.3.18 (fixed floor, AvaloniaAiInspector.Agent.csproj) where it is not - no pragma
        // needed here (the method still exists at 12.x runtime).
        using var stream = new MemoryStream();
        if (background is { } color)
        {
            // Render always clears the target first (it drives the clearing overload of
            // CreateDrawingContext internally), so a background fill cannot precede Render on the
            // same bitmap - composite instead: fill a second bitmap, then draw the rendered
            // content over it (design §8.4 background note).
            using var composited = new RenderTargetBitmap(pixelSize, dpi);
            using (var ctx = composited.CreateDrawingContext(true))
            {
                // Fill/dest use the composited bitmap's own logical (DIP) size, not the source
                // `size` derived from the target's Bounds - PixelSize.FromSize rounds up
                // (Math.Ceiling), so a fractional-size visual or non-integer scaling would
                // otherwise leave the rounded-up edge row/column unfilled and undrawn, i.e.
                // transparent, even though a background was requested.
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

    // Rejects an oversized target before any bitmap allocation (design §4 bounded responses).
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

    // Null Ref -> first app root (design §7 roots order); given Ref -> resolve (staleness first)
    // then require a Visual, since RenderTargetBitmap.Render only accepts one. MaxBytes is
    // checked after ref resolution in the Ref-present branch (codebase convention, established by
    // the M4 ResourceService review fix): a stale Ref reports StaleSnapshot even when MaxBytes is
    // also invalid.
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
