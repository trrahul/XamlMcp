using Microsoft.Maui.Controls;
using XamlMcp.Maui.Assets;
using XamlMcp.Maui.Nodes;
using XamlMcp.Maui.Observation;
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
        MauiObservationService observation,
        MauiCoordinateService coordinates,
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
        Observation = observation;
        Coordinates = coordinates;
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
    public MauiObservationService Observation { get; }
    public MauiCoordinateService Coordinates { get; }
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
        var tree = new MauiTreeService(nodes, roots);
        var logicalJournal = new MauiLogicalJournal();
        return new MauiInspectorComposition(
            dispatcher,
            nodes,
            tree,
            platform.Action is { } action
                ? new MauiPropertyService(nodes, platform.ViewResolver, action)
                : new MauiPropertyService(nodes),
            new MauiStyleService(nodes),
            new MauiResourceService(nodes, applicationResources),
            new MauiCommandService(nodes),
            platform.PackagedFiles is { } packagedFiles
                ? new MauiAssetService(packagedFiles)
                : null,
            new MauiObservationService(
                nodes,
                roots,
                logicalJournal,
                tree,
                platform.Journal,
                platform.ViewResolver,
                platform.Screenshot),
            new MauiCoordinateService(nodes, roots),
            platform);
    }
}

/// <summary>Platform backends selected once by target composition; null means unavailable.</summary>
internal sealed record MauiPlatformServices(
    IMauiPlatformViewResolver ViewResolver,
    IMauiScreenshotBackend? Screenshot,
    IMauiInputBackend? Input,
    IMauiActionBackend? Action,
    IMauiPackagedFileBackend? PackagedFiles,
    IMauiPlatformJournal Journal);
