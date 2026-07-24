using System.Reflection;
using System.Text.Json;
using XamlMcp.Agent.Hosting;
using XamlMcp.Avalonia.Assets;
using XamlMcp.Avalonia.Compat;
using XamlMcp.Avalonia.Dispatch;
using XamlMcp.Avalonia.Interaction;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Observation;
using XamlMcp.Avalonia.Values;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia;

/// <summary>Routes each camelCased wire method to its backing inspection service.</summary>
public sealed class InspectorService : IAgentEndpoint
{
    private readonly AvaloniaCompat _compat;
    private readonly TreeService _tree;
    private readonly PropertyService _properties;
    private readonly StyleService _styles;
    private readonly ResourceService _resources;
    private readonly ScreenshotService _screenshots;
    private readonly PseudoClassService _pseudoClasses;
    private readonly InputService _input;
    private readonly ActionService _actions;
    private readonly AssetService _assets;
    private readonly ObservationService _observation;
    private readonly UiDispatcher _dispatcher;
    private readonly IReadOnlyDictionary<string, MethodEntry> _methods;

    // One entry per wire method: routing and capability advertisement cannot drift apart.
    private sealed record MethodEntry(
        string CapabilityKey,
        bool Enabled,
        Func<JsonRpcRequest, CancellationToken, Task<object?>> Handler);

    /// <summary>Creates the service.</summary>
    public InspectorService(
        AvaloniaCompat compat, NodeRegistry nodes, IRootsProvider roots,
        PopupRegistry popups, UiDispatcher dispatcher)
    {
        _compat = compat ?? throw new ArgumentNullException(nameof(compat));
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(popups);
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

        _tree = new TreeService(nodes, roots);
        _properties = new PropertyService(nodes);
        _styles = new StyleService(nodes, _compat.GetAppliedStyleFrames);
        _resources = new ResourceService(nodes);
        _screenshots = new ScreenshotService(nodes, roots);
        _pseudoClasses = new PseudoClassService(nodes);
        _input = new InputService(nodes, roots, _compat);
        _actions = new ActionService(nodes);
        _assets = new AssetService();
        _observation = new ObservationService(nodes, roots, popups, _tree);

        var compatCapabilities = _compat.Capabilities;
        _methods = new Dictionary<string, MethodEntry>(StringComparer.Ordinal)
        {
            [ProtocolMethods.GetTree] = new("tree", true, (request, ct) => RunOnUiThread<object?>(
                () => _tree.GetTree(Params<TreeRequest>(request)), ct)),
            [ProtocolMethods.Search] = new("search", true, (request, ct) => RunOnUiThread<object?>(
                () => _tree.Search(Params<SearchRequest>(request)), ct)),
            [ProtocolMethods.GetAncestors] = new("ancestors", true, (request, ct) => RunOnUiThread<object?>(
                () => _tree.GetAncestors(Params<NodeRef>(request)), ct)),
            [ProtocolMethods.GetProps] = new("props", true, (request, ct) => RunOnUiThread<object?>(
                () => _properties.GetProps(Params<PropsRequest>(request)), ct)),
            [ProtocolMethods.SetProp] = new("set-prop", true, (request, ct) =>
                RunObserved<SetPropRequest, SetPropResult>(
                    request, r => r.Observe, r => r.Ref,
                    r => _properties.SetProp(r),
                    (result, digest, snapshot) => result with { Digest = digest, Snapshot = snapshot },
                    ct)),
            [ProtocolMethods.GetStyles] = new("styles", compatCapabilities.StyleDiagnostics,
                (request, ct) => RunOnUiThread<object?>(
                    () => _styles.GetStyles(Params<NodeRef>(request)), ct)),
            [ProtocolMethods.GetResources] = new("resources", true, (request, ct) => RunOnUiThread<object?>(
                () => _resources.GetResources(Params<ResourcesRequest>(request)), ct)),
            [ProtocolMethods.Screenshot] = new("screenshot", true, (request, ct) => RunOnUiThread<object?>(
                () => _screenshots.Capture(Params<ScreenshotRequest>(request)), ct)),
            [ProtocolMethods.PseudoClass] = new("pseudo-class", true, (request, ct) =>
                RunObserved<PseudoClassRequest, PseudoClassResult>(
                    request, r => r.Observe, r => r.Ref,
                    r => _pseudoClasses.Set(r),
                    (result, digest, snapshot) => result with { Digest = digest, Snapshot = snapshot },
                    ct)),
            [ProtocolMethods.Input] = new("input", true, (request, ct) =>
                RunObservedAsync<InputRequest, InputResult>(
                    request, r => r.Observe, r => r.Ref,
                    r => _input.InputAsync(r),
                    (result, digest, snapshot) => result with { Digest = digest, Snapshot = snapshot },
                    ct)),
            [ProtocolMethods.InvokeAction] = new("action", true, (request, ct) =>
                RunObserved<ActionRequest, ActionResult>(
                    request, r => r.Observe, r => r.Ref,
                    r => _actions.InvokeAction(r),
                    (result, digest, snapshot) => result with { Digest = digest, Snapshot = snapshot },
                    ct)),
            // UI-thread dispatched like everything else: AssetLoader's assembly-name cache is an
            // unsynchronized Dictionary shared with the app's own UI-thread asset loads - a
            // background-thread call would race it.
            [ProtocolMethods.GetAssets] = new("assets", true, (request, ct) => RunOnUiThread<object?>(
                () => _assets.GetAssets(), ct)),
            [ProtocolMethods.OpenAsset] = new("open-asset", true, (request, ct) => RunOnUiThread<object?>(
                () => _assets.OpenAsset(Params<OpenAssetRequest>(request)), ct)),
        };
    }

    /// <summary>Builds the capabilities descriptor for this agent, including its enabled tools.</summary>
    public CapabilitiesDto BuildCapabilities()
    {
        var compatCapabilities = _compat.Capabilities;
        return new CapabilitiesDto(
            Product: "XamlMcp.Avalonia",
            ProductVersion: typeof(InspectorService).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0",
            ProtocolVersion: ProtocolInfo.ProtocolVersion,
            FrameworkId: "avalonia",
            FrameworkVersion: compatCapabilities.AvaloniaVersion,
            Tools: BuildTools(compatCapabilities));
    }

    // Method-backed entries come from the routing registry; the rest are feature flags
    // refining a method's behavior (framework predicates, shim-gated mechanisms), not
    // methods themselves.
    private Dictionary<string, bool> BuildTools(CompatCapabilities compatCapabilities)
    {
        var tools = new Dictionary<string, bool>();
        foreach (var entry in _methods.Values)
        {
            tools[entry.CapabilityKey] = entry.Enabled;
        }

        tools["search.styleClass"] = true;
        tools["search.pseudoClass"] = true;
        tools["input-raw"] = compatCapabilities.RawInput;
        tools["input-routed"] = tools["input"];
        tools["action.command"] = true;
        tools["observe"] = true;
        return tools;
    }

    /// <summary>Dispatches every JSON-RPC method except authenticate.</summary>
    public Task<object?> HandleAsync(JsonRpcRequest request, CancellationToken cancellationToken)
    {
        if (request.Method == ProtocolMethods.GetCapabilities)
        {
            return Task.FromResult<object?>(BuildCapabilities());
        }

        if (_methods.TryGetValue(request.Method, out var entry))
        {
            return entry.Handler(request, cancellationToken);
        }

        throw new InspectorRpcException(
            InspectorErrorCode.MethodNotFound, $"Unknown method '{request.Method}'.");
    }

    private Task<T> RunOnUiThread<T>(Func<T> operation, CancellationToken cancellationToken)
        => _dispatcher.RunAsync(operation, timeout: null, cancellationToken);

    /// <summary>Dispatches one mutating method under the observe cycle; settle time adds to the timeout budget.</summary>
    // Settle rides on top of, not within, the budget: otherwise a long settle would eat the
    // whole budget and misreport outcome-indeterminate.
    private Task<object?> RunObserved<TRequest, TResult>(
        JsonRpcRequest request,
        Func<TRequest, ObserveOptionsDto?> observe,
        Func<TRequest, NodeRef?> scope,
        Func<TRequest, TResult> mutate,
        Func<TResult, ChangeDigestDto?, ObservedSnapshotDto?, TResult> attach,
        CancellationToken cancellationToken) where TRequest : new()
        => RunObservedAsync(request, observe, scope,
            r => Task.FromResult(mutate(r)), attach, cancellationToken);

    private Task<object?> RunObservedAsync<TRequest, TResult>(
        JsonRpcRequest request,
        Func<TRequest, ObserveOptionsDto?> observe,
        Func<TRequest, NodeRef?> scope,
        Func<TRequest, Task<TResult>> mutate,
        Func<TResult, ChangeDigestDto?, ObservedSnapshotDto?, TResult> attach,
        CancellationToken cancellationToken) where TRequest : new()
    {
        var typed = Params<TRequest>(request);
        var options = observe(typed);
        var timeout = UiDispatcher.DefaultTimeout
            + TimeSpan.FromMilliseconds(ProtocolObserveRules.EffectiveSettleMs(options));

        return _dispatcher.RunAsync<object?>(async () =>
        {
            var (result, digest, snapshot) =
                await _observation.RunObservedAsync(options, scope(typed), () => mutate(typed));
            return attach(result, digest, snapshot);
        }, timeout, cancellationToken);
    }

    /// <summary>Deserializes params into T, or returns a default instance when omitted.</summary>
    /// <exception cref="InspectorRpcException">Params does not deserialize as T.</exception>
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
        catch (JsonException ex)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, $"Malformed params for '{request.Method}': {ex.Message}");
        }
    }
}
