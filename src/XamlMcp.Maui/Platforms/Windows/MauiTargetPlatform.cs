using XamlMcp.Maui.Platform;
using XamlMcp.Maui.Platforms.Windows;

namespace XamlMcp.Maui.Composition;

/// <summary>Windows target selection.</summary>
internal static class MauiTargetPlatform
{
    public static MauiPlatformServices Services => WindowsMauiComposition.Services;
}
