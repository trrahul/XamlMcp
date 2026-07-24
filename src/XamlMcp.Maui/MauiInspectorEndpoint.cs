using System.Collections.Frozen;
using System.Reflection;
using System.Text.Json;
using Microsoft.Maui.Controls;
using XamlMcp.Agent.Hosting;
using XamlMcp.Maui.Assets;
using XamlMcp.Maui.Composition;
using XamlMcp.Maui.Dispatch;
using XamlMcp.Maui.Nodes;
using XamlMcp.Maui.Observation;
using XamlMcp.Maui.Platform;
using XamlMcp.Maui.Styles;
using XamlMcp.Maui.Values;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Maui;

/// <summary>Capability-gated JSON-RPC endpoint for MAUI logical nodes.</summary>
public sealed class MauiInspectorEndpoint : IAgentEndpoint
{
    private readonly IMauiPlatformDispatcher _dispatcher;
    private readonly MauiNodeRegistry _nodes;
    private readonly MauiTreeService _tree;
    private readonly MauiPropertyService _properties;
    private readonly MauiStyleService _styles;
    private readonly MauiResourceService _resources;
    private readonly MauiCommandService _commands;
    private readonly MauiAssetService? _assets;
    private readonly MauiObservationService _observation;
    private readonly MauiPlatformServices _platform;
    private readonly IReadOnlyList<MauiCapabilityDescriptor> _descriptors;
    private readonly FrozenDictionary<string, MauiCapabilityDescriptor> _methods;

    /// <summary>Creates the logical endpoint with the current target's platform selection.</summary>
    public MauiInspectorEndpoint(
        MauiDispatcher dispatcher,
        IMauiRootsProvider roots,
        Func<ResourceDictionary?>? applicationResources = null)
        : this(MauiInspectorComposition.Create(
            dispatcher,
            roots,
            applicationResources,
            MauiTargetPlatform.Services))
    {
    }

    internal MauiInspectorEndpoint(MauiInspectorComposition composition)
    {
        ArgumentNullException.ThrowIfNull(composition);
        _dispatcher = composition.Dispatcher;
        _nodes = composition.Nodes;
        _tree = composition.Tree;
        _properties = composition.Properties;
        _styles = composition.Styles;
        _resources = composition.Resources;
        _commands = composition.Commands;
        _assets = composition.Assets;
        _observation = composition.Observation;
        _platform = composition.Platform;

        _descriptors =
        [
            Route("tree", ProtocolMethods.GetTree, (request, cancellationToken) => Dispatch(
                () => _tree.GetTree(Params<TreeRequest>(request)), cancellationToken)),
            Route("search", ProtocolMethods.Search, (request, cancellationToken) => Dispatch(
                () => _tree.Search(Params<SearchRequest>(request)), cancellationToken)),
            Route("ancestors", ProtocolMethods.GetAncestors, (request, cancellationToken) => Dispatch(
                () => _tree.GetAncestors(Params<NodeRef>(request)), cancellationToken)),
            Route("props", ProtocolMethods.GetProps, (request, cancellationToken) => _dispatcher.RunAsync<object?>(
                async token => await _properties.GetPropsAsync(
                    Params<PropsRequest>(request), token).ConfigureAwait(false),
                cancellationToken: cancellationToken)),
            Route("set-prop", ProtocolMethods.SetProp, HandleSetProp),
            Route("styles", ProtocolMethods.GetStyles, (request, cancellationToken) => Dispatch(
                () => _styles.GetStyles(Params<NodeRef>(request)), cancellationToken)),
            Route("resources", ProtocolMethods.GetResources, (request, cancellationToken) => Dispatch(
                () => _resources.GetResources(Params<ResourcesRequest>(request)), cancellationToken)),
            OptionalRoute("screenshot", ProtocolMethods.Screenshot,
                _platform.ScreenshotAvailable ? HandleScreenshot : null),
            DisabledRoute("pseudo-class", ProtocolMethods.PseudoClass),
            OptionalRoute("input", ProtocolMethods.Input, _platform.InputAvailable ? HandleInput : null),
            Route("action", ProtocolMethods.InvokeAction, HandleAction),
            OptionalRoute("assets", ProtocolMethods.GetAssets, _assets is null ? null : HandleGetAssets),
            OptionalRoute("open-asset", ProtocolMethods.OpenAsset, _assets is null ? null : HandleOpenAsset),
            Flag("search.styleClass", enabled: true),
            Flag("search.pseudoClass", enabled: false),
            Flag("props.complete", enabled: false),
            Flag("input-raw", _platform.InputAvailable && _platform.Input.SupportsRaw),
            Flag(
                "input-routed",
                _platform.InputAvailable
                    && string.Equals(_platform.Input.Mechanism, "routed", StringComparison.Ordinal)),
            Flag("action.command", enabled: true),
            Flag("observe", enabled: true),
        ];
        _methods = _descriptors
            .Where(descriptor => descriptor.Method is not null)
            .ToFrozenDictionary(descriptor => descriptor.Method!, StringComparer.Ordinal);
    }

    internal IReadOnlyList<MauiCapabilityDescriptor> Descriptors => _descriptors;

    /// <inheritdoc />
    public CapabilitiesDto BuildCapabilities()
    {
        var tools = _descriptors.ToDictionary(
            descriptor => descriptor.CapabilityKey,
            descriptor => descriptor.Enabled,
            StringComparer.Ordinal);
        return new CapabilitiesDto(
            Product: "XamlMcp.Maui",
            ProductVersion: typeof(MauiInspectorEndpoint).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? "0.0.0",
            ProtocolVersion: ProtocolInfo.ProtocolVersion,
            FrameworkId: "maui",
            FrameworkVersion: typeof(Application).Assembly.GetName().Version?.ToString() ?? "unknown",
            Tools: tools);
    }

    /// <inheritdoc />
    public Task<object?> HandleAsync(JsonRpcRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Method == ProtocolMethods.GetCapabilities)
        {
            return Task.FromResult<object?>(BuildCapabilities());
        }
        if (!_methods.TryGetValue(request.Method, out var descriptor))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.MethodNotFound,
                $"Unknown method '{request.Method}'.");
        }
        if (!descriptor.Enabled || descriptor.Handler is null)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.UnsupportedCapability,
                $"MAUI capability '{descriptor.CapabilityKey}' is unavailable.");
        }
        return descriptor.Handler(request, cancellationToken);
    }

    private Task<object?> Dispatch(Func<object?> callback, CancellationToken cancellationToken)
        => _dispatcher.RunAsync(
            _ => Task.FromResult(callback()),
            cancellationToken: cancellationToken);

    private Task<object?> HandleSetProp(
        JsonRpcRequest request,
        CancellationToken cancellationToken)
    {
        var parameters = Params<SetPropRequest>(request);
        return _dispatcher.RunAsync<object?>(async token =>
        {
            var observed = await _observation.RunObservedAsync(
                parameters.Observe,
                parameters.Ref,
                _ => Task.FromResult(_properties.SetProp(parameters)),
                token);
            return observed.Result with
            {
                Digest = observed.Digest,
                Snapshot = observed.Snapshot,
            };
        }, timeout: ObservationTimeout(parameters.Observe), cancellationToken: cancellationToken);
    }

    private Task<object?> HandleAction(
        JsonRpcRequest request,
        CancellationToken cancellationToken)
    {
        var parameters = Params<ActionRequest>(request);
        return _dispatcher.RunAsync<object?>(async token =>
        {
            var observed = await _observation.RunObservedAsync(
                parameters.Observe,
                parameters.Ref,
                async mutationToken =>
                {
                    if (string.Equals(parameters.Pattern, "command", StringComparison.Ordinal))
                    {
                        return _commands.InvokeAction(parameters);
                    }
                    if (!_platform.PlatformActionsAvailable)
                    {
                        throw new InspectorRpcException(
                            InspectorErrorCode.UnsupportedCapability,
                            "This MAUI target has no platform action backend.");
                    }
                    var logical = _nodes.Resolve(parameters.Ref);
                    using var lease = await _platform.ViewResolver.ResolveAsync(
                        logical, mutationToken);
                    lease.EnsureCurrent();
                    return await _platform.Action.InvokeAsync(
                        lease, parameters, mutationToken);
                },
                token);
            return observed.Result with
            {
                Digest = observed.Digest,
                Snapshot = observed.Snapshot,
            };
        }, timeout: ObservationTimeout(parameters.Observe), cancellationToken: cancellationToken);
    }

    private Task<object?> HandleScreenshot(
        JsonRpcRequest request,
        CancellationToken cancellationToken)
    {
        var parameters = Params<ScreenshotRequest>(request);
        return _dispatcher.RunAsync<object?>(async token =>
        {
            MauiPlatformViewLease? lease = null;
            try
            {
                if (parameters.Ref is { } reference)
                {
                    lease = await _platform.ViewResolver.ResolveAsync(
                        _nodes.Resolve(reference), token);
                }
                return await _platform.Screenshot.CaptureAsync(lease, parameters, token);
            }
            finally { lease?.Dispose(); }
        }, cancellationToken: cancellationToken);
    }

    private Task<object?> HandleInput(
        JsonRpcRequest request,
        CancellationToken cancellationToken)
    {
        var parameters = Params<InputRequest>(request);
        return _dispatcher.RunAsync<object?>(async token =>
        {
            var observed = await _observation.RunObservedAsync(
                parameters.Observe,
                parameters.Ref,
                async mutationToken =>
                {
                    MauiPlatformViewLease? lease = null;
                    try
                    {
                        if (parameters.Ref is { } reference)
                        {
                            lease = await _platform.ViewResolver.ResolveAsync(
                                _nodes.Resolve(reference), mutationToken);
                        }
                        return await _platform.Input.SendAsync(
                            lease, parameters, mutationToken);
                    }
                    finally { lease?.Dispose(); }
                },
                token);
            return observed.Result with
            {
                Digest = observed.Digest,
                Snapshot = observed.Snapshot,
            };
        }, timeout: ObservationTimeout(parameters.Observe), cancellationToken: cancellationToken);
    }

    private async Task<object?> HandleGetAssets(
        JsonRpcRequest request,
        CancellationToken cancellationToken)
        => await _assets!.GetAssetsAsync(cancellationToken).ConfigureAwait(false);

    private async Task<object?> HandleOpenAsset(
        JsonRpcRequest request,
        CancellationToken cancellationToken)
        => await _assets!.OpenAssetAsync(
            Params<OpenAssetRequest>(request),
            cancellationToken).ConfigureAwait(false);

    private static TimeSpan ObservationTimeout(ObserveOptionsDto? options)
        => MauiDispatcher.DefaultTimeout +
            TimeSpan.FromMilliseconds(ProtocolObserveRules.EffectiveSettleMs(options));

    private static MauiCapabilityDescriptor Route(
        string capabilityKey,
        string method,
        Func<JsonRpcRequest, CancellationToken, Task<object?>> handler)
        => new(capabilityKey, method, true, handler);

    private static MauiCapabilityDescriptor DisabledRoute(string capabilityKey, string method)
        => new(capabilityKey, method, false, null);

    private static MauiCapabilityDescriptor OptionalRoute(
        string capabilityKey,
        string method,
        Func<JsonRpcRequest, CancellationToken, Task<object?>>? handler)
        => new(capabilityKey, method, handler is not null, handler);

    private static MauiCapabilityDescriptor Flag(string capabilityKey, bool enabled)
        => new(capabilityKey, null, enabled, null);

    private static T Params<T>(JsonRpcRequest request) where T : new()
    {
        if (request.Params is not { } element)
        {
            return new T();
        }
        try
        {
            return element.Deserialize<T>(InspectorJson.Options) ?? new T();
        }
        catch (JsonException exception)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"Malformed params for '{request.Method}': {exception.Message}");
        }
    }
}
