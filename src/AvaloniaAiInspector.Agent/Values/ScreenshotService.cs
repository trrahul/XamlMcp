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
    /// <summary>Executes one screenshot capture. UI thread only.</summary>
    /// <exception cref="InspectorRpcException">
    /// Staleness codes from <see cref="NodeRegistry.Resolve"/> when <c>request.Ref</c> is given;
    /// <see cref="InspectorErrorCode.InvalidQuery"/> if the resolved node is not a <see cref="Visual"/>,
    /// there is no root to fall back to when <c>request.Ref</c> is null, the target has empty
    /// bounds, <c>request.Background</c> does not parse, or <c>request.MaxBytes</c> is
    /// non-positive; <see cref="InspectorErrorCode.TooLarge"/> if the encoded PNG exceeds
    /// <c>request.MaxBytes</c>.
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
        var dpi = new Vector(96 * scaling, 96 * scaling);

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
                ctx.FillRectangle(new ImmutableSolidColorBrush(color), new Rect(size));
                ctx.DrawImage(rendered, new Rect(size));
            }

            composited.Save(stream);
        }
        else
        {
            rendered.Save(stream);
        }

        var bytes = stream.ToArray();
        if (bytes.Length > request.MaxBytes)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"screenshot is {bytes.Length} bytes, exceeding maxBytes {request.MaxBytes}");
        }

        return new ScreenshotResult("png", pixelSize.Width, pixelSize.Height, scaling, bytes);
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
