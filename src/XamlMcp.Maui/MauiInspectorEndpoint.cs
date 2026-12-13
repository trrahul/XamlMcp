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
    private readonly MauiCoordinateService _coordinates;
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
        _coordinates = composition.Coordinates;
        _platform = composition.Platform;

        _descriptors =
        [
            Route("tree", ProtocolMethods.GetTree, (request, cancellationToken) => Dispatch(
                () => _tree.GetTree(JsonRpcParams.Deserialize<TreeRequest>(request)), cancellationToken)),
            Route("search", ProtocolMethods.Search, (request, cancellationToken) => Dispatch(
                () => _tree.Search(JsonRpcParams.Deserialize<SearchRequest>(request)), cancellationToken)),
            Route("ancestors", ProtocolMethods.GetAncestors, (request, cancellationToken) => Dispatch(
                () => _tree.GetAncestors(_tree.Resolve(JsonRpcParams.Deserialize<TargetRequest>(request).Target)), cancellationToken)),
            Route("props", ProtocolMethods.GetProps, (request, cancellationToken) => _dispatcher.RunAsync<object?>(
                async token => await _properties.GetPropsAsync(
                    ResolveProps(JsonRpcParams.Deserialize<PropsRequest>(request)), token).ConfigureAwait(false),
                cancellationToken: cancellationToken)),
            Route("set-prop", ProtocolMethods.SetProp, HandleSetProp),
            Route("styles", ProtocolMethods.GetStyles, (request, cancellationToken) => Dispatch(
                () => _styles.GetStyles(_tree.Resolve(JsonRpcParams.Deserialize<TargetRequest>(request).Target)), cancellationToken)),
            DisabledRoute("bindings", ProtocolMethods.GetBindings),
            DisabledRoute("failures", ProtocolMethods.GetFailures),
            Route("resources", ProtocolMethods.GetResources, (request, cancellationToken) => Dispatch(
                () => { var value = JsonRpcParams.Deserialize<ResourcesRequest>(request); return _resources.GetResources(value with { Ref = ResolveOptional(value.Target) }); }, cancellationToken)),
            OptionalRoute("screenshot", ProtocolMethods.Screenshot,
                _platform.Screenshot is not null ? HandleScreenshot : null),
            DisabledRoute("wait-for", ProtocolMethods.WaitFor),
            Route("hit-test", ProtocolMethods.HitTest, (request, cancellationToken) => Dispatch(
                () => _coordinates.HitTest(JsonRpcParams.Deserialize<HitTestRequest>(request)), cancellationToken)),
            DisabledRoute("pseudo-classes", ProtocolMethods.GetPseudoClasses),
            DisabledRoute("pseudo-class", ProtocolMethods.PseudoClass),
            OptionalRoute("input", ProtocolMethods.Input, _platform.Input is not null ? HandleInput : null),
            Route("action", ProtocolMethods.InvokeAction, HandleAction),
            OptionalRoute("assets", ProtocolMethods.GetAssets, _assets is null ? null : HandleGetAssets),
            OptionalRoute("open-asset", ProtocolMethods.OpenAsset, _assets is null ? null : HandleOpenAsset),
            Flag("search.styleClass", enabled: true),
            Flag("search.pseudoClass", enabled: false),
            Flag("props.complete", enabled: false),
            Flag("props.sourceLocation", _properties.SourceLocationsEnabled),
            Flag("screenshot.nodeMap", enabled: false),
            Flag("input-raw", _platform.Input is { SupportsRaw: true }),
            Flag(
                "input-routed",
                _platform.Input is { } input
                    && string.Equals(input.Mechanism, "routed", StringComparison.Ordinal)),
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
        var parameters = JsonRpcParams.Deserialize<SetPropRequest>(request);
        return RunObserved(
            parameters.Observe,
            parameters.Target,
            (reference, _) => Task.FromResult(_properties.SetProp(parameters with { Ref = reference!.Value })),
            (result, digest, snapshot) => result with { Digest = digest, Snapshot = snapshot },
            cancellationToken);
    }

    private Task<object?> HandleAction(
        JsonRpcRequest request,
        CancellationToken cancellationToken)
    {
        var parameters = JsonRpcParams.Deserialize<ActionRequest>(request);
        return RunObserved(
            parameters.Observe,
            parameters.Target,
            async (reference, mutationToken) =>
            {
                var resolved = parameters with { Ref = reference!.Value };
                if (string.Equals(resolved.Pattern, "command", StringComparison.Ordinal))
                {
                    return _commands.InvokeAction(resolved);
                }
                if (_platform.Action is not { } action)
                {
                    throw new InspectorRpcException(
                        InspectorErrorCode.UnsupportedCapability,
                        "This MAUI target has no platform action backend.");
                }
                var logical = _nodes.Resolve(resolved.Ref);
                using var lease = await _platform.ViewResolver.ResolveAsync(logical, mutationToken);
                lease.EnsureCurrent();
                return await action.InvokeAsync(lease, resolved, mutationToken);
            },
            (result, digest, snapshot) => result with { Digest = digest, Snapshot = snapshot },
            cancellationToken);
    }

    private Task<object?> HandleScreenshot(
        JsonRpcRequest request,
        CancellationToken cancellationToken)
    {
        var parameters = JsonRpcParams.Deserialize<ScreenshotRequest>(request);
        if (parameters.IncludeNodeMap)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.UnsupportedCapability,
                "MAUI capability 'screenshot.nodeMap' is unavailable.");
        }

        return _dispatcher.RunAsync<object?>(async token =>
        {
            var resolved = parameters with { Ref = ResolveOptional(parameters.Target) };
            using var lease = await ResolveOptionalLeaseAsync(resolved.Ref, token);
            return await _platform.Screenshot!.CaptureAsync(lease, resolved, token);
        }, cancellationToken: cancellationToken);
    }

    private Task<object?> HandleInput(
        JsonRpcRequest request,
        CancellationToken cancellationToken)
    {
        var parameters = JsonRpcParams.Deserialize<InputRequest>(request);
        return RunObserved(
            parameters.Observe,
            parameters.Target,
            async (reference, mutationToken) =>
            {
                var resolved = parameters with { Ref = reference };
                using var lease = await ResolveOptionalLeaseAsync(reference, mutationToken);
                return await _platform.Input!.SendAsync(lease, resolved, mutationToken);
            },
            (result, digest, snapshot) => result with { Digest = digest, Snapshot = snapshot },
            cancellationToken);
    }

    private async Task<MauiPlatformViewLease?> ResolveOptionalLeaseAsync(
        NodeRef? reference,
        CancellationToken token)
        => reference is { } value
            ? await _platform.ViewResolver.ResolveAsync(_nodes.Resolve(value), token)
            : null;

    private NodeRef? ResolveOptional(TargetDto? target) => target is null ? null : _tree.Resolve(target);

    private PropsRequest ResolveProps(PropsRequest request)
        => request with { Ref = _tree.Resolve(request.Target) };

    private Task<object?> RunObserved<TRes>(
        ObserveOptionsDto? observe,
        TargetDto? target,
        Func<NodeRef?, CancellationToken, Task<TRes>> mutate,
        Func<TRes, ChangeDigestDto?, ObservedSnapshotDto?, TRes> attach,
        CancellationToken ct)
        => _dispatcher.RunAsync<object?>(async token =>
        {
            var scope = ResolveOptional(target);
            var o = await _observation.RunObservedAsync<TRes>(
                observe, scope, mutationToken => mutate(scope, mutationToken), token);
            return attach(o.Result, o.Digest, o.Snapshot);
        }, timeout: ObservationTimeout(observe), cancellationToken: ct);

    private async Task<object?> HandleGetAssets(
        JsonRpcRequest request,
        CancellationToken cancellationToken)
        => await _assets!.GetAssetsAsync(cancellationToken).ConfigureAwait(false);

    private async Task<object?> HandleOpenAsset(
        JsonRpcRequest request,
        CancellationToken cancellationToken)
        => await _assets!.OpenAssetAsync(
            JsonRpcParams.Deserialize<OpenAssetRequest>(request),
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

}
