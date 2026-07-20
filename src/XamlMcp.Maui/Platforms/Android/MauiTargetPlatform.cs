using XamlMcp.Maui.Platform;
using XamlMcp.Maui.Platforms.Android;

namespace XamlMcp.Maui.Composition;

/// <summary>Android target selection.</summary>
internal static class MauiTargetPlatform
{
    public static MauiPlatformServices Services => AndroidMauiComposition.Services;
}
