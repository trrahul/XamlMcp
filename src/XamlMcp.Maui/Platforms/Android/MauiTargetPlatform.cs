using XamlMcp.Maui.Platform;

namespace XamlMcp.Maui.Composition;

/// <summary>Android target selection; concrete services replace the fallback in Tasks 10–12.</summary>
internal static class MauiTargetPlatform
{
    public static MauiPlatformServices Services => MauiUnavailablePlatform.Services;
}
