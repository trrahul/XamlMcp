using System.Reflection;
using System.Text.Json;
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

/// <summary>
/// Maps wire methods onto the agent services. Wire names: <c>authenticate</c> (handled by the
/// host), <c>getCapabilities</c>, <c>getTree</c>, <c>search</c>, <c>getAncestors</c>,
/// <c>getProps</c>, <c>setProp</c>, <c>getStyles</c>, <c>getResources</c>, <c>screenshot</c>,
/// <c>pseudoClass</c>, <c>input</c>, <c>invokeAction</c>, <c>getAssets</c>, <c>openAsset</c> —
/// the design §7/§8.3 RPC column, camelCased. Every method runs through the serialized
/// <see cref="UiDispatcher"/> (§4) — including <c>getAssets</c>/<c>openAsset</c>, whose
/// AssetLoader path shares an unsynchronized cache with the app's UI thread.
/// <c>setProp</c>/<c>pseudoClass</c>/<c>input</c>/<c>invokeAction</c> additionally mutate the
/// target.
/// </summary>
public sealed class InspectorService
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

    /// <summary>
    /// Creates the service over the resolved compat layer, composing <see cref="TreeService"/>,
    /// <see cref="PropertyService"/>, <see cref="StyleService"/> and <see cref="ResourceService"/>
    /// internally over one shared <paramref name="nodes"/> registry (§6: node ids/snapshots are
    /// shared identity across every node-scoped RPC). The <paramref name="popups"/> registry
    /// feeds the §8.5 observation journal.
    /// </summary>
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
    }

    /// <summary>Agent self-description for authenticate/getCapabilities (design §5.3).</summary>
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
            Tools: new Dictionary<string, bool>
            {
                // Shim-gated flags forwarded from the M2 compat layer; framework-extension
                // predicates report explicitly (amendment A1). Unimplemented tools are omitted
                // until their milestone lands.
                ["tree"] = true,
                ["search"] = true,
                ["search.styleClass"] = true,
                ["search.pseudoClass"] = true,
                ["ancestors"] = true,
                ["props"] = true,
                ["set-prop"] = true,
                ["styles"] = compatCapabilities.StyleDiagnostics,
                ["input"] = true,
                ["input-raw"] = compatCapabilities.RawInput,
                ["action"] = true,
                ["action.command"] = true,
                ["assets"] = true,
                ["open-asset"] = true,
                ["resources"] = true,
                ["screenshot"] = true,
                ["pseudo-class"] = true,
                ["observe"] = true,
            });
    }

    /// <summary>The post-auth JSON-RPC handler (the pipe host handles authenticate itself).</summary>
    public Task<object?> HandleAsync(JsonRpcRequest request, CancellationToken cancellationToken)
        => request.Method switch
        {
            "getCapabilities" => Task.FromResult<object?>(BuildCapabilities()),
            "getTree" => RunOnUiThread<object?>(
                () => _tree.GetTree(Params<TreeRequest>(request)), cancellationToken),
            "search" => RunOnUiThread<object?>(
                () => _tree.Search(Params<SearchRequest>(request)), cancellationToken),
            "getAncestors" => RunOnUiThread<object?>(
                () => _tree.GetAncestors(Params<NodeRef>(request)), cancellationToken),
            "getProps" => RunOnUiThread<object?>(
                () => _properties.GetProps(Params<PropsRequest>(request)), cancellationToken),
            "setProp" => RunObserved<SetPropRequest, SetPropResult>(
                request, r => r.Observe, r => r.Ref,
                r => _properties.SetProp(r),
                (result, digest, snapshot) => result with { Digest = digest, Snapshot = snapshot },
                cancellationToken),
            "getStyles" => RunOnUiThread<object?>(
                () => _styles.GetStyles(Params<NodeRef>(request)), cancellationToken),
            "getResources" => RunOnUiThread<object?>(
                () => _resources.GetResources(Params<ResourcesRequest>(request)), cancellationToken),
            "screenshot" => RunOnUiThread<object?>(
                () => _screenshots.Capture(Params<ScreenshotRequest>(request)), cancellationToken),
            "pseudoClass" => RunObserved<PseudoClassRequest, PseudoClassResult>(
                request, r => r.Observe, r => r.Ref,
                r => _pseudoClasses.Set(r),
                (result, digest, snapshot) => result with { Digest = digest, Snapshot = snapshot },
                cancellationToken),
            "input" => RunObserved<InputRequest, InputResult>(
                request, r => r.Observe, r => r.Ref,
                r => _input.Input(r),
                (result, digest, snapshot) => result with { Digest = digest, Snapshot = snapshot },
                cancellationToken),
            "invokeAction" => RunObserved<ActionRequest, ActionResult>(
                request, r => r.Observe, r => r.Ref,
                r => _actions.InvokeAction(r),
                (result, digest, snapshot) => result with { Digest = digest, Snapshot = snapshot },
                cancellationToken),
            // UI-thread dispatched like everything else: AssetLoader's assembly-name cache is an
            // unsynchronized Dictionary shared with the app's own UI-thread asset loads (see
            // AssetService class doc) - a background-thread call would race it.
            "getAssets" => RunOnUiThread<object?>(() => _assets.GetAssets(), cancellationToken),
            "openAsset" => RunOnUiThread<object?>(
                () => _assets.OpenAsset(Params<OpenAssetRequest>(request)), cancellationToken),
            _ => throw new InspectorRpcException(
                InspectorErrorCode.MethodNotFound, $"Unknown method '{request.Method}'."),
        };

    private Task<T> RunOnUiThread<T>(Func<T> operation, CancellationToken cancellationToken)
        => _dispatcher.RunAsync(operation, timeout: null, cancellationToken);

    /// <summary>Dispatches one mutating method under the §8.5 observe cycle. The settle window
    /// rides ON TOP of the normal §4 timeout budget — otherwise a long settle would eat the
    /// whole budget and misreport <c>outcome-indeterminate</c>.</summary>
    private Task<object?> RunObserved<TRequest, TResult>(
        JsonRpcRequest request,
        Func<TRequest, ObserveOptionsDto?> observe,
        Func<TRequest, NodeRef?> scope,
        Func<TRequest, TResult> mutate,
        Func<TResult, ChangeDigestDto?, ObservedSnapshotDto?, TResult> attach,
        CancellationToken cancellationToken) where TRequest : new()
    {
        var typed = Params<TRequest>(request);
        var options = observe(typed);
        var enabled = options?.Enabled ?? true;
        var settle = TimeSpan.FromMilliseconds(
            Math.Clamp(options?.SettleMs ?? 250, 0, ObservationService.MaxSettleMs));
        var timeout = UiDispatcher.DefaultTimeout + (enabled ? settle : TimeSpan.Zero);

        return _dispatcher.RunAsync<object?>(async () =>
        {
            var (result, digest, snapshot) =
                await _observation.RunObservedAsync(options, scope(typed), () => mutate(typed));
            return attach(result, digest, snapshot);
        }, timeout, cancellationToken);
    }

    /// <summary>
    /// Deserializes params, defaulting when omitted. A missing node ref degrades to
    /// <c>default(NodeRef)</c> = snapshot 0, which the registry reports as stale-snapshot —
    /// the accurate instruction (re-query) for a client that sent no usable ref.
    /// </summary>
    /// <exception cref="InspectorRpcException">
    /// <see cref="InspectorErrorCode.InvalidQuery"/> if <c>request.Params</c> does not deserialize
    /// as <typeparamref name="T"/> (wrong JSON shape or types) - otherwise a raw
    /// <see cref="JsonException"/> would escape as a generic internal error instead of a typed one.
    /// </exception>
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
