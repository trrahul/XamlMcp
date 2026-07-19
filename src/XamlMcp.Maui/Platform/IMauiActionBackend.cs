using XamlMcp.Protocol;

namespace XamlMcp.Maui.Platform;

/// <summary>Discovers and invokes platform accessibility or automation actions.</summary>
internal interface IMauiActionBackend
{
    IReadOnlyList<string> GetPatterns(MauiPlatformViewLease target);

    Task<ActionResult> InvokeAsync(
        MauiPlatformViewLease target,
        ActionRequest request,
        CancellationToken cancellationToken);
}
