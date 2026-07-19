using XamlMcp.Maui.Platform;
using XamlMcp.Maui.Platforms.Android;

namespace XamlMcp.Maui.Composition;

/// <summary>Android target selection; Task 12 replaces unavailable interaction backends.</summary>
internal static class MauiTargetPlatform
{
    public static MauiPlatformServices Services => AndroidMauiComposition.Services;
}
