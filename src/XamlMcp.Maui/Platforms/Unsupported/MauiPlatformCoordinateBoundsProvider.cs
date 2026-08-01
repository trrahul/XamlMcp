using Microsoft.Maui;
using XamlMcp.Protocol;

namespace XamlMcp.Maui.Observation;

internal static class MauiPlatformCoordinateBoundsProvider
{
    public static bool TryGetBounds(
        IVisualTreeElement node,
        IVisualTreeElement root,
        out RectDto bounds)
    {
        bounds = default!;
        return false;
    }
}
