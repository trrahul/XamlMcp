using XamlMcp.Maui.Composition;
using XamlMcp.Maui.Platform;

namespace XamlMcp.Maui.Platforms.Unsupported;

/// <summary>Neutral-target platform selection.</summary>
internal static class UnsupportedMauiPlatform
{
    public static MauiPlatformServices Services => MauiUnavailablePlatform.Services;
}
