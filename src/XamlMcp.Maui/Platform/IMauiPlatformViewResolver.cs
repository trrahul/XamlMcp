using Microsoft.Maui;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Maui.Platform;

/// <summary>Resolves a logical element's current platform view for one dispatched operation.</summary>
internal interface IMauiPlatformViewResolver
{
    ValueTask<MauiPlatformViewLease> ResolveAsync(
        IVisualTreeElement element,
        CancellationToken cancellationToken);
}

/// <summary>Short-lived neutral ownership wrapper for one current handler/platform view pair.</summary>
internal sealed class MauiPlatformViewLease : IDisposable
{
    private readonly Func<bool> _isCurrent;
    private object? _platformView;
    private object? _owner;

    public MauiPlatformViewLease(
        IVisualTreeElement logicalElement,
        object platformView,
        object owner,
        Func<bool> isCurrent)
    {
        LogicalElement = logicalElement ?? throw new ArgumentNullException(nameof(logicalElement));
        _platformView = platformView ?? throw new ArgumentNullException(nameof(platformView));
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        _isCurrent = isCurrent ?? throw new ArgumentNullException(nameof(isCurrent));
    }

    public IVisualTreeElement LogicalElement { get; }

    public object PlatformView
        => _platformView ?? throw Stale("The platform-view lease has ended.");

    public object Owner
        => _owner ?? throw Stale("The platform-view lease has ended.");

    public void EnsureCurrent()
    {
        if (_platformView is null || !_isCurrent())
        {
            throw Stale("The MAUI handler or platform view changed during the operation.");
        }
    }

    public void Dispose()
    {
        _platformView = null;
        _owner = null;
    }

    private static InspectorRpcException Stale(string message)
        => new(InspectorErrorCode.UnsupportedCapability, message);
}
