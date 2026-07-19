using XamlMcp.Maui.Platform;

namespace XamlMcp.Maui.Composition;

/// <summary>Windows target selection; concrete services replace the fallback in Task 8.</summary>
internal static class MauiTargetPlatform
{
    public static MauiPlatformServices Services => MauiUnavailablePlatform.Services;
}
