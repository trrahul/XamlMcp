using XamlMcp.Protocol;

namespace XamlMcp.Maui.Platform;

/// <summary>Captures a bounded root or current platform view.</summary>
internal interface IMauiScreenshotBackend
{
    Task<ScreenshotResult> CaptureAsync(
        MauiPlatformViewLease? target,
        ScreenshotRequest request,
        CancellationToken cancellationToken);
}
