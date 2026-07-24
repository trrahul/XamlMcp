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
    private readonly FrozenDictionary<string, MethodEntry> _methods;

    /// <summary>Creates an endpoint with every capability disabled.</summary>
    public WinUiInspectorEndpoint()
        : this(dispatcher: null, windows: null, compose: false)
    {
    }

    internal WinUiInspectorEndpoint(WinUiDispatcher dispatcher, WinUiWindowRegistry windows)
        : this(
            dispatcher ?? throw new ArgumentNullException(nameof(dispatcher)),
            windows ?? throw new ArgumentNullException(nameof(windows)),
            compose: true)
    {
    }

    private WinUiInspectorEndpoint(
        WinUiDispatcher? dispatcher,
        WinUiWindowRegistry? windows,
        bool compose)
    {
        _ = compose;
        _dispatcher = dispatcher;
        if (dispatcher is not null && windows is not null)
        {
            var nodes = new WinUiNodeRegistry(dispatcher.Queue);
            var roots = new WinUiPopupRegistry(windows);
            _tree = new WinUiTreeService(
                nodes,
                roots);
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
        }

        _methods = new Dictionary<string, MethodEntry>(StringComparer.Ordinal)
        {
            [ProtocolMethods.GetTree] = TreeMethod(
                "tree",
                (request, cancellationToken) => Dispatch(
                    () => _tree!.GetTree(Params<TreeRequest>(request)),
                    cancellationToken)),
            [ProtocolMethods.Search] = TreeMethod(
                "search",
                (request, cancellationToken) => Dispatch(
                    () => _tree!.Search(Params<SearchRequest>(request)),
                    cancellationToken)),
            [ProtocolMethods.GetAncestors] = TreeMethod(
                "ancestors",
                (request, cancellationToken) => Dispatch(
                    () => _tree!.GetAncestors(Params<NodeRef>(request)),
                    cancellationToken)),
            [ProtocolMethods.GetProps] = ServiceMethod(
                "props",
                _properties,
                (request, cancellationToken) => Dispatch(
                    () => _properties!.GetProps(Params<PropsRequest>(request)), cancellationToken)),
            [ProtocolMethods.SetProp] = ServiceMethod(
                "set-prop",
                _properties,
                (request, cancellationToken) =>
                {
                    var parameters = Params<SetPropRequest>(request);
                    return DispatchObserved(
                        () => ObservedSetProp(parameters, cancellationToken),
                        parameters.Observe,
                        cancellationToken);
                }),
            [ProtocolMethods.GetStyles] = ServiceMethod(
                "styles",
                _styles,
                (request, cancellationToken) => Dispatch(
                    () => _styles!.GetStyles(Params<NodeRef>(request)), cancellationToken)),
            [ProtocolMethods.GetResources] = ServiceMethod(
                "resources",
                _resources,
                (request, cancellationToken) => Dispatch(
                    () => _resources!.GetResources(Params<ResourcesRequest>(request)), cancellationToken)),
            [ProtocolMethods.Screenshot] = ServiceMethod(
                "screenshot",
                _screenshot,
                (request, cancellationToken) => DispatchAsync(
                    async () => await _screenshot!.CaptureAsync(
                        Params<ScreenshotRequest>(request), cancellationToken),
                    cancellationToken)),
            [ProtocolMethods.PseudoClass] = Disabled("pseudo-class"),
            [ProtocolMethods.Input] = ServiceMethod(
                "input",
                _input,
                (request, cancellationToken) =>
                {
                    var parameters = Params<InputRequest>(request);
                    return DispatchObserved(
                        () => ObservedInput(parameters, cancellationToken),
                        parameters.Observe,
                        cancellationToken);
                }),
            [ProtocolMethods.InvokeAction] = ServiceMethod(
                "action",
                _actions,
                (request, cancellationToken) =>
                {
                    var parameters = Params<ActionRequest>(request);
                    return DispatchObserved(
                        () => ObservedAction(parameters, cancellationToken),
                        parameters.Observe,
                        cancellationToken);
                }),
            [ProtocolMethods.GetAssets] = ServiceMethod(
                "assets",
                _assets,
                (request, cancellationToken) => Task.FromResult<object?>(_assets!.GetAssets())),
            [ProtocolMethods.OpenAsset] = ServiceMethod(
                "open-asset",
                _assets,
                (request, cancellationToken) => Task.FromResult<object?>(
                    _assets!.OpenAsset(Params<OpenAssetRequest>(request)))),
        }.ToFrozenDictionary(StringComparer.Ordinal);
    }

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

    private async Task<object?> ObservedSetProp(
        SetPropRequest request,
        CancellationToken cancellationToken)
    {
        var observed = await _observation!.RunObservedAsync(
            request.Observe,
            request.Ref,
            () => _properties!.SetProp(request),
            cancellationToken);
        return observed.Result with { Digest = observed.Digest, Snapshot = observed.Snapshot };
    }

    private async Task<object?> ObservedAction(
        ActionRequest request,
        CancellationToken cancellationToken)
    {
        var observed = await _observation!.RunObservedAsync(
            request.Observe,
            request.Ref,
            () => _actions!.InvokeActionAsync(request, cancellationToken),
            cancellationToken);
        return observed.Result with { Digest = observed.Digest, Snapshot = observed.Snapshot };
    }

    private async Task<object?> ObservedInput(
        InputRequest request,
        CancellationToken cancellationToken)
    {
        var observed = await _observation!.RunObservedAsync(
            request.Observe,
            request.Ref,
            () => _input!.Input(request, cancellationToken),
            cancellationToken);
        return observed.Result with { Digest = observed.Digest, Snapshot = observed.Snapshot };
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
        catch (Exception exception) when (exception is JsonException
            or InvalidOperationException or NotSupportedException)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"Malformed params for '{request.Method}': {exception.Message}");
        }
    }

    private sealed record MethodEntry(
        string CapabilityKey,
        bool Enabled,
        Func<JsonRpcRequest, CancellationToken, Task<object?>>? Handler);
}
