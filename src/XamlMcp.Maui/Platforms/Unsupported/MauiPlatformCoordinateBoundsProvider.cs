using Microsoft.Maui;
using XamlMcp.Protocol;

namespace XamlMcp.Maui.Observation;

internal static class MauiPlatformCoordinateBoundsProvider
{
    public static bool TryGetScaling(IVisualTreeElement root, out double scaling)
    {
        scaling = default;
        return false;
    }

    public static bool TryGetBounds(
        IVisualTreeElement node,
        IVisualTreeElement root,
        out RectDto bounds)
    {
        bounds = default!;
        return false;
    }
}
