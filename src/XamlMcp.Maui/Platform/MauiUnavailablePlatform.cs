using Microsoft.Maui;
using XamlMcp.Maui.Composition;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Maui.Platform;

/// <summary>Honest fallback used until a target composes a concrete platform service.</summary>
internal sealed class MauiUnavailablePlatform : IMauiPlatformViewResolver, IMauiPlatformJournal
{
    private static readonly MauiUnavailablePlatform s_instance = new();

    public static MauiPlatformServices Services { get; } = new(
        s_instance, null, null, null, null, s_instance);

    public long Version => 0;

    public ValueTask<MauiPlatformViewLease> ResolveAsync(
        IVisualTreeElement element,
        CancellationToken cancellationToken)
        => ValueTask.FromException<MauiPlatformViewLease>(Unavailable());

    public MauiPlatformJournalSlice Since(long version, int maxEntries) => new([], 0);

    private static InspectorRpcException Unavailable()
        => new(
            InspectorErrorCode.UnsupportedCapability,
            "This MAUI target has no platform backend.");
}
