using Microsoft.Maui;
using XamlMcp.Maui.Composition;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Maui.Platform;

/// <summary>Honest fallback used until a target composes a concrete platform service.</summary>
internal sealed class MauiUnavailablePlatform :
    IMauiPlatformViewResolver,
    IMauiScreenshotBackend,
    IMauiInputBackend,
    IMauiActionBackend,
    IMauiPackagedFileBackend,
    IMauiPlatformJournal
{
    private static readonly MauiUnavailablePlatform s_instance = new();

    public static MauiPlatformServices Services { get; } = new(
        s_instance,
        s_instance,
        s_instance,
        s_instance,
        s_instance,
        s_instance,
        PackagedFilesAvailable: false);

    public bool SupportsRaw => false;
    public string Mechanism => "unsupported";
    public long Version => 0;

    public ValueTask<MauiPlatformViewLease> ResolveAsync(
        IVisualTreeElement element,
        CancellationToken cancellationToken)
        => ValueTask.FromException<MauiPlatformViewLease>(Unavailable());

    public Task<ScreenshotResult> CaptureAsync(
        MauiPlatformViewLease? target,
        ScreenshotRequest request,
        CancellationToken cancellationToken)
        => Task.FromException<ScreenshotResult>(Unavailable());

    public Task<InputResult> SendAsync(
        MauiPlatformViewLease? target,
        InputRequest request,
        CancellationToken cancellationToken)
        => Task.FromException<InputResult>(Unavailable());

    public IReadOnlyList<string> GetPatterns(MauiPlatformViewLease target) => [];

    public Task<ActionResult> InvokeAsync(
        MauiPlatformViewLease target,
        ActionRequest request,
        CancellationToken cancellationToken)
        => Task.FromException<ActionResult>(Unavailable());

    public ValueTask<Stream> OpenAsync(string logicalName, CancellationToken cancellationToken)
        => ValueTask.FromException<Stream>(Unavailable());

    public MauiPlatformJournalSlice Since(long version, int maxEntries) => new([], 0);

    private static InspectorRpcException Unavailable()
        => new(
            InspectorErrorCode.UnsupportedCapability,
            "This MAUI target has no platform backend.");
}
