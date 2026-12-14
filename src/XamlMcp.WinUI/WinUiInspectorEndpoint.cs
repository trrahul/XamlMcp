using System.Collections.Frozen;
using System.Reflection;
using System.Text.Json;
using Microsoft.UI.Xaml;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Assets;
using XamlMcp.WinUI.Dispatch;
using XamlMcp.WinUI.Interaction;
using XamlMcp.WinUI.Nodes;
using XamlMcp.WinUI.Observation;
using XamlMcp.WinUI.Rendering;
using XamlMcp.WinUI.Values;
using XamlMcp.WinUI.Windows;

namespace XamlMcp.WinUI;

/// <summary>Capability-gated JSON-RPC endpoint for one WinUI session.</summary>
public sealed class WinUiInspectorEndpoint : IAgentEndpoint
{
    private static readonly TimeSpan ObservationProcessingBudget = TimeSpan.FromSeconds(10);
    private readonly WinUiDispatcher? _dispatcher;
    private readonly WinUiTreeService? _tree;
    private readonly WinUiPropertyService? _properties;
    private readonly WinUiStyleService? _styles;
    private readonly WinUiResourceService? _resources;
    private readonly WinUiScreenshotService? _screenshot;
    private readonly WinUiActionService? _actions;
    private readonly WinUiInputService? _input;
    private readonly WinUiAssetService? _assets;
    private readonly WinUiObservationService? _observation;
    private readonly WinUiCoordinateService? _coordinates;
    private readonly FrozenDictionary<string, MethodEntry> _methods;

    /// <summary>Creates an endpoint with every capability disabled.</summary>
    public WinUiInspectorEndpoint()
    {
        _methods = BuildMethods();
    }

    internal WinUiInspectorEndpoint(WinUiDispatcher dispatcher, WinUiWindowRegistry windows)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        ArgumentNullException.ThrowIfNull(windows);

        var nodes = new WinUiNodeRegistry(dispatcher.Queue);
        var roots = new WinUiPopupRegistry(windows);
        _tree = new WinUiTreeService(nodes, roots);
        _properties = new WinUiPropertyService(nodes);
        _styles = new WinUiStyleService(nodes);
        _resources = new WinUiResourceService(nodes);
        _screenshot = new WinUiScreenshotService(nodes, roots);
        _actions = new WinUiActionService(nodes);
        _input = new WinUiInputService(nodes, windows);
        _assets = new WinUiAssetService();
        _observation = new WinUiObservationService(
            nodes,
            roots,
            windows,
            new WinUiTopLevelJournal(),
            _tree);
        _coordinates = new WinUiCoordinateService(nodes, () => roots.GetRoots());
        _methods = BuildMethods();
    }

    private FrozenDictionary<string, MethodEntry> BuildMethods()
        => new Dictionary<string, MethodEntry>(StringComparer.Ordinal)
        {
            [ProtocolMethods.GetTree] = TreeMethod(
                "tree",
                (request, cancellationToken) => Dispatch(
                    () => _tree!.GetTree(JsonRpcParams.Deserialize<TreeRequest>(request)),
                    cancellationToken)),
            [ProtocolMethods.Search] = TreeMethod(
                "search",
                (request, cancellationToken) => Dispatch(
                    () => _tree!.Search(JsonRpcParams.Deserialize<SearchRequest>(request)),
                    cancellationToken)),
            [ProtocolMethods.GetAncestors] = TreeMethod(
                "ancestors",
                (request, cancellationToken) => Dispatch(
                    () => _tree!.GetAncestors(_tree.Resolve(JsonRpcParams.Deserialize<TargetRequest>(request).Target)),
                    cancellationToken)),
            [ProtocolMethods.GetProps] = ServiceMethod(
                "props",
                _properties,
                (request, cancellationToken) => Dispatch(
                    () => { var value = JsonRpcParams.Deserialize<PropsRequest>(request); return _properties!.GetProps(value with { Ref = _tree!.Resolve(value.Target) }); }, cancellationToken)),
            [ProtocolMethods.SetProp] = ObservedMethod<SetPropRequest>(
                "set-prop", _properties, request => request.Observe, ObservedSetProp),
            [ProtocolMethods.GetStyles] = ServiceMethod(
                "styles",
                _styles,
                (request, cancellationToken) => Dispatch(
                    () => _styles!.GetStyles(_tree!.Resolve(JsonRpcParams.Deserialize<TargetRequest>(request).Target)), cancellationToken)),
            [ProtocolMethods.GetBindings] = Disabled("bindings"),
            [ProtocolMethods.GetFailures] = Disabled("failures"),
            [ProtocolMethods.GetResources] = ServiceMethod(
                "resources",
                _resources,
                (request, cancellationToken) => Dispatch(
                    () => { var value = JsonRpcParams.Deserialize<ResourcesRequest>(request); return _resources!.GetResources(value with { Ref = ResolveOptional(value.Target) }); }, cancellationToken)),
            [ProtocolMethods.Screenshot] = ServiceMethod(
                "screenshot",
                _screenshot,
                (request, cancellationToken) => DispatchAsync(
                    async () => await _screenshot!.CaptureAsync(
                        ResolveScreenshot(JsonRpcParams.Deserialize<ScreenshotRequest>(request)), cancellationToken),
                    cancellationToken)),
            [ProtocolMethods.WaitFor] = Disabled("wait-for"),
            [ProtocolMethods.HitTest] = ServiceMethod(
                "hit-test",
                _coordinates,
                (request, cancellationToken) => Dispatch(
                    () => _coordinates!.HitTest(JsonRpcParams.Deserialize<HitTestRequest>(request)),
                    cancellationToken)),
            [ProtocolMethods.GetPseudoClasses] = Disabled("pseudo-classes"),
            [ProtocolMethods.PseudoClass] = Disabled("pseudo-class"),
            [ProtocolMethods.Input] = ObservedMethod<InputRequest>(
                "input", _input, request => request.Observe, ObservedInput),
            [ProtocolMethods.InvokeAction] = ObservedMethod<ActionRequest>(
                "action", _actions, request => request.Observe, ObservedAction),
            [ProtocolMethods.GetAssets] = ServiceMethod(
                "assets",
                _assets,
                (request, cancellationToken) => Task.FromResult<object?>(_assets!.GetAssets())),
            [ProtocolMethods.OpenAsset] = ServiceMethod(
                "open-asset",
                _assets,
                (request, cancellationToken) => Task.FromResult<object?>(
                    _assets!.OpenAsset(JsonRpcParams.Deserialize<OpenAssetRequest>(request)))),
        }.ToFrozenDictionary(StringComparer.Ordinal);

    private Task<object?> Dispatch(Func<object?> operation, CancellationToken cancellationToken)
        => _dispatcher!.RunAsync(operation, cancellationToken: cancellationToken);

    private Task<object?> DispatchAsync(
        Func<Task<object?>> operation,
        CancellationToken cancellationToken)
        => _dispatcher!.RunAsync(operation, cancellationToken: cancellationToken);

    private Task<object?> DispatchObserved(
        Func<Task<object?>> operation,
        ObserveOptionsDto? options,
        CancellationToken cancellationToken)
        => _dispatcher!.RunAsync(
            operation,
            timeout: WinUiDispatcher.DefaultTimeout
                + ObservationProcessingBudget
                + TimeSpan.FromMilliseconds(ProtocolObserveRules.EffectiveSettleMs(options)),
            cancellationToken: cancellationToken);

    private Task<object?> ObservedSetProp(SetPropRequest request, CancellationToken cancellationToken)
    {
        request = request with { Ref = _tree!.Resolve(request.Target) };
        return RunObserved(
            request.Observe,
            request.Ref,
            () => Task.FromResult(_properties!.SetProp(request)),
            (r, d, s) => r with { Digest = d, Snapshot = s },
            cancellationToken);
    }

    private Task<object?> ObservedAction(ActionRequest request, CancellationToken cancellationToken)
    {
        request = request with { Ref = _tree!.Resolve(request.Target) };
        return RunObserved(
            request.Observe,
            request.Ref,
            () => _actions!.InvokeActionAsync(request, cancellationToken),
            (r, d, s) => r with { Digest = d, Snapshot = s },
            cancellationToken);
    }

    private Task<object?> ObservedInput(InputRequest request, CancellationToken cancellationToken)
    {
        request = request with { Ref = ResolveOptional(request.Target) };
        return RunObserved(
            request.Observe,
            request.Ref,
            () => Task.FromResult(_input!.Input(request, cancellationToken)),
            (r, d, s) => r with { Digest = d, Snapshot = s },
            cancellationToken);
    }

    private NodeRef? ResolveOptional(TargetDto? target) => target is null ? null : _tree!.Resolve(target);

    private ScreenshotRequest ResolveScreenshot(ScreenshotRequest request)
    {
        if (request.IncludeNodeMap)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.UnsupportedCapability,
                "WinUI capability 'screenshot.nodeMap' is unavailable.");
        }

        return request with { Ref = ResolveOptional(request.Target) };
    }

    private async Task<object?> RunObserved<TResult>(
        ObserveOptionsDto? options,
        NodeRef? scope,
        Func<Task<TResult>> mutate,
        Func<TResult, ChangeDigestDto?, ObservedSnapshotDto?, TResult> attach,
        CancellationToken cancellationToken)
    {
        var observed = await _observation!.RunObservedAsync(options, scope, mutate, cancellationToken);
        return attach(observed.Result, observed.Digest, observed.Snapshot);
    }

    private MethodEntry TreeMethod(
        string capabilityKey,
        Func<JsonRpcRequest, CancellationToken, Task<object?>> handler)
        => _tree is null
            ? Disabled(capabilityKey)
            : new MethodEntry(capabilityKey, Enabled: true, handler);

    private static MethodEntry ServiceMethod(
        string capabilityKey,
        object? service,
        Func<JsonRpcRequest, CancellationToken, Task<object?>> handler)
        => service is null
            ? Disabled(capabilityKey)
            : new MethodEntry(capabilityKey, Enabled: true, handler);

    private MethodEntry ObservedMethod<TRequest>(
        string capabilityKey,
        object? service,
        Func<TRequest, ObserveOptionsDto?> getObserve,
        Func<TRequest, CancellationToken, Task<object?>> observe)
        where TRequest : new()
        => ServiceMethod(capabilityKey, service, (request, cancellationToken) =>
        {
            var parameters = JsonRpcParams.Deserialize<TRequest>(request);
            return DispatchObserved(
                () => observe(parameters, cancellationToken),
                getObserve(parameters),
                cancellationToken);
        });

    /// <inheritdoc />
    public CapabilitiesDto BuildCapabilities()
    {
        var tools = _methods.Values.ToDictionary(
            entry => entry.CapabilityKey,
            entry => entry.Enabled,
            StringComparer.Ordinal);
        tools["tree.logical"] = false;
        tools["search.styleClass"] = false;
        tools["search.pseudoClass"] = false;
        tools["props.complete"] = false;
        tools["props.sourceLocation"] = false;
        tools["screenshot.nodeMap"] = false;
        tools["input-raw"] = tools["input"];
        tools["input-routed"] = false;
        tools["action.command"] = tools["action"];
        tools["observe"] = _observation is not null;

        return new CapabilitiesDto(
            Product: "XamlMcp.WinUI",
            ProductVersion: typeof(WinUiInspectorEndpoint).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? "0.0.0",
            ProtocolVersion: ProtocolInfo.ProtocolVersion,
            FrameworkId: "winui",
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

        if (!_methods.TryGetValue(request.Method, out var entry))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.MethodNotFound,
                $"Unknown method '{request.Method}'.");
        }

        if (!entry.Enabled || entry.Handler is null)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.UnsupportedCapability,
                $"WinUI capability '{entry.CapabilityKey}' is unavailable.");
        }

        return entry.Handler(request, cancellationToken);
    }

    private static MethodEntry Disabled(string capabilityKey)
        => new(capabilityKey, Enabled: false, Handler: null);

    private sealed record MethodEntry(
        string CapabilityKey,
        bool Enabled,
        Func<JsonRpcRequest, CancellationToken, Task<object?>>? Handler);
}
