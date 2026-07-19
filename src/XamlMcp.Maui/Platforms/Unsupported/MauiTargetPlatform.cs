using XamlMcp.Maui.Platform;

namespace XamlMcp.Maui.Composition;

internal static class MauiTargetPlatform
{
    public static MauiPlatformServices Services => MauiUnavailablePlatform.Services;
}
