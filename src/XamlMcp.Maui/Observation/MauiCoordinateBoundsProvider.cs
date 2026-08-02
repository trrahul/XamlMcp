using Microsoft.Maui;
using XamlMcp.Protocol;

namespace XamlMcp.Maui.Observation;

internal interface IMauiCoordinateBoundsProvider
{
    bool TryGetBounds(IVisualTreeElement node, IVisualTreeElement root, out RectDto bounds);
    bool TryGetScaling(IVisualTreeElement root, out double scaling);
}

/// <summary>Resolves transformed root-logical bounds from native views or MAUI logical geometry.</summary>
internal sealed class MauiCoordinateBoundsProvider : IMauiCoordinateBoundsProvider
{
    public bool TryGetBounds(
        IVisualTreeElement node,
        IVisualTreeElement root,
        out RectDto bounds)
    {
        if (MauiPlatformCoordinateBoundsProvider.TryGetBounds(node, root, out bounds))
        {
            return true;
        }
        return TryGetLogicalBounds(node, root, out bounds);
    }

    public bool TryGetScaling(IVisualTreeElement root, out double scaling)
    {
        if (MauiPlatformCoordinateBoundsProvider.TryGetScaling(root, out scaling)
            && double.IsFinite(scaling)
            && scaling > 0)
        {
            return true;
        }
        scaling = default;
        return false;
    }

    private static bool TryGetLogicalBounds(
        IVisualTreeElement node,
        IVisualTreeElement root,
        out RectDto bounds)
    {
        bounds = default!;
        if (node is not IView nodeView || root is not IView rootView
            || !FiniteSize(nodeView.Frame) || !FiniteSize(rootView.Frame))
        {
            return false;
        }

        var points = new[]
        {
            new CoordinatePoint(0, 0),
            new CoordinatePoint(nodeView.Frame.Width, 0),
            new CoordinatePoint(0, nodeView.Frame.Height),
            new CoordinatePoint(nodeView.Frame.Width, nodeView.Frame.Height),
        };
        var current = node;
        var visited = new HashSet<IVisualTreeElement>(ReferenceEqualityComparer.Instance);
        while (!ReferenceEquals(current, root))
        {
            if (!visited.Add(current) || current is not IView currentView) return false;
            for (var index = 0; index < points.Length; index++)
            {
                if (!TryTransformToParent(points[index], currentView, out points[index])) return false;
            }
            current = current.GetVisualParent()!;
            if (current is null) return false;
        }

        var left = points.Min(point => point.X);
        var top = points.Min(point => point.Y);
        var right = points.Max(point => point.X);
        var bottom = points.Max(point => point.Y);
        if (!new[] { left, top, right, bottom }.All(double.IsFinite)) return false;
        bounds = new RectDto(left, top, right - left, bottom - top);
        return true;
    }

    private static bool TryTransformToParent(
        CoordinatePoint point,
        IView view,
        out CoordinatePoint transformed)
    {
        transformed = default;
        var frame = view.Frame;
        if (!FiniteFrame(frame)) return false;

        var anchorX = view.AnchorX * frame.Width;
        var anchorY = view.AnchorY * frame.Height;
        var scaleX = view.Scale * view.ScaleX;
        var scaleY = view.Scale * view.ScaleY;
        var radians = view.Rotation * Math.PI / 180d;
        if (!new[]
            {
                anchorX, anchorY, scaleX, scaleY, radians,
                view.TranslationX, view.TranslationY,
            }.All(double.IsFinite))
        {
            return false;
        }

        var x = (point.X - anchorX) * scaleX;
        var y = (point.Y - anchorY) * scaleY;
        var cosine = Math.Cos(radians);
        var sine = Math.Sin(radians);
        transformed = new CoordinatePoint(
            x * cosine - y * sine + anchorX + frame.X + view.TranslationX,
            x * sine + y * cosine + anchorY + frame.Y + view.TranslationY);
        return double.IsFinite(transformed.X) && double.IsFinite(transformed.Y);
    }

    private static bool FiniteSize(Microsoft.Maui.Graphics.Rect frame)
        => double.IsFinite(frame.Width) && frame.Width >= 0
            && double.IsFinite(frame.Height) && frame.Height >= 0;

    private static bool FiniteFrame(Microsoft.Maui.Graphics.Rect frame)
        => FiniteSize(frame) && double.IsFinite(frame.X) && double.IsFinite(frame.Y);

    private readonly record struct CoordinatePoint(double X, double Y);
}
