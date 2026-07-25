using Microsoft.Maui;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Maui.Platform;

internal static class MauiHandlerResolution
{
    public static (IElement Logical, IElementHandler Handler, TView View) RequirePlatformView<TView>(
        IVisualTreeElement element,
        string platformViewDescription)
        where TView : class
    {
        if (element is not IElement logical)
        {
            throw Unsupported("the MAUI logical node does not expose a handler");
        }
        var handler = logical.Handler
            ?? throw Unsupported("the MAUI logical node has no connected handler");
        if (!ReferenceEquals(handler.VirtualView, logical))
        {
            throw Unsupported("the MAUI handler belongs to a different virtual view");
        }
        if (handler.PlatformView is not TView view)
        {
            throw Unsupported($"the MAUI handler does not expose {platformViewDescription}");
        }
        return (logical, handler, view);
    }

    public static InspectorRpcException Unsupported(string message)
        => new(InspectorErrorCode.UnsupportedCapability, message);
}
