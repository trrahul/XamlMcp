using Microsoft.Maui.Hosting;

namespace XamlMcp.Maui.Platform;

/// <summary>Registers target lifecycle callbacks without exposing target SDK types.</summary>
internal interface IMauiPlatformLifecycle
{
    void Configure(MauiAppBuilder builder, Action ensureStarted);
}
