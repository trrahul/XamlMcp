using Microsoft.Maui;
using XamlMcp.Protocol;
using NativeView = Android.Views.View;

namespace XamlMcp.Maui.Observation;

internal static class MauiPlatformCoordinateBoundsProvider
{
    public static bool TryGetScaling(IVisualTreeElement root, out double scaling)
    {
        scaling = default;
        if (root is not IElement rootElement
            || rootElement.Handler?.PlatformView is not NativeView nativeRoot)
        {
            return false;
        }
        var density = nativeRoot.Resources?.DisplayMetrics?.Density ?? 0f;
        if (!float.IsFinite(density) || density <= 0) return false;
        scaling = density;
        return true;
    }

    public static bool TryGetBounds(
        IVisualTreeElement node,
        IVisualTreeElement root,
        out RectDto bounds)
    {
        bounds = default!;
        if (node is not IElement nodeElement || root is not IElement rootElement
            || nodeElement.Handler?.PlatformView is not NativeView nativeNode
            || rootElement.Handler?.PlatformView is not NativeView nativeRoot
            || nativeNode.Width < 0 || nativeNode.Height < 0)
        {
            return false;
        }

        var global = new Android.Graphics.Rect();
        var rootLocation = new int[2];
        if (!nativeNode.GetGlobalVisibleRect(global)) return false;
        nativeRoot.GetLocationOnScreen(rootLocation);
        var density = nativeRoot.Resources?.DisplayMetrics?.Density ?? 1f;
        if (!float.IsFinite(density) || density <= 0) return false;
        bounds = new RectDto(
            (global.Left - rootLocation[0]) / density,
            (global.Top - rootLocation[1]) / density,
            global.Width() / density,
            global.Height() / density);
        return true;
    }
}
