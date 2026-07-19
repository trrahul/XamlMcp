using Microsoft.Maui.Controls;
using XamlMcp.Maui.Assets;
using XamlMcp.Maui.Nodes;
using XamlMcp.Maui.Platform;
using XamlMcp.Maui.Styles;
using XamlMcp.Maui.Values;

namespace XamlMcp.Maui.Composition;

/// <summary>Shared logical services plus the current target's narrow platform backends.</summary>
internal sealed class MauiInspectorComposition
{
    private MauiInspectorComposition(
        IMauiPlatformDispatcher dispatcher,
        MauiNodeRegistry nodes,
        MauiTreeService tree,
        MauiPropertyService properties,
        MauiStyleService styles,
        MauiResourceService resources,
        MauiCommandService commands,
        MauiAssetService? assets,
        MauiPlatformServices platform)
    {
        Dispatcher = dispatcher;
        Nodes = nodes;
        Tree = tree;
        Properties = properties;
        Styles = styles;
        Resources = resources;
        Commands = commands;
        Assets = assets;
        Platform = platform;
    }

    public IMauiPlatformDispatcher Dispatcher { get; }
    public MauiNodeRegistry Nodes { get; }
    public MauiTreeService Tree { get; }
    public MauiPropertyService Properties { get; }
    public MauiStyleService Styles { get; }
    public MauiResourceService Resources { get; }
    public MauiCommandService Commands { get; }
    public MauiAssetService? Assets { get; }
    public MauiPlatformServices Platform { get; }

    public static MauiInspectorComposition Create(
        IMauiPlatformDispatcher dispatcher,
        IMauiRootsProvider roots,
        Func<ResourceDictionary?>? applicationResources,
        MauiPlatformServices platform)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(platform);
        var nodes = new MauiNodeRegistry();
        return new MauiInspectorComposition(
            dispatcher,
            nodes,
            new MauiTreeService(nodes, roots),
            new MauiPropertyService(nodes, platform.ViewResolver, platform.Action),
            new MauiStyleService(nodes),
            new MauiResourceService(nodes, applicationResources),
            new MauiCommandService(nodes),
            platform.PackagedFilesAvailable
                ? new MauiAssetService(platform.PackagedFiles)
                : null,
            platform);
    }
}

/// <summary>Platform backends selected once by target composition.</summary>
internal sealed record MauiPlatformServices(
    IMauiPlatformViewResolver ViewResolver,
    IMauiScreenshotBackend Screenshot,
    IMauiInputBackend Input,
    IMauiActionBackend Action,
    IMauiPackagedFileBackend PackagedFiles,
    IMauiPlatformJournal Journal,
    bool PackagedFilesAvailable);
