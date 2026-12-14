using System.Reflection;
using System.Text.Json;
using XamlMcp.Agent.Hosting;
using XamlMcp.Avalonia.Assets;
using XamlMcp.Avalonia.Compat;
using XamlMcp.Avalonia.Dispatch;
using XamlMcp.Avalonia.Diagnostics;
using XamlMcp.Avalonia.Interaction;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Observation;
using XamlMcp.Avalonia.Values;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia;

/// <summary>Routes each camelCased wire method to its backing inspection service.</summary>
public sealed class InspectorService : IAgentEndpoint, IAttachmentScopedEndpoint
{
    private readonly AvaloniaCompat _compat;
    private readonly TreeService _tree;
    private readonly PropertyService _properties;
    private readonly StyleService _styles;
    private readonly BindingDiagnosticsService _bindings;
    private readonly ResourceService _resources;
    private readonly ScreenshotService _screenshots;
    private readonly PseudoClassService _pseudoClasses;
    private readonly InputService _input;
    private readonly ActionService _actions;
    private readonly AssetService _assets;
    private readonly ObservationService _observation;
    private readonly WaitForService _waitFor;
    private readonly CoordinateService _coordinates;
    private readonly WaitForCoordinator _waitCoordinator = new();
    private readonly UiDispatcher _dispatcher;
    private readonly FailureJournal _failures = new();
    private readonly object _failureMonitorGate = new();
    private LazyAttachmentMonitor? _failureMonitor;
    private readonly IReadOnlyDictionary<string, MethodEntry> _methods;

    // One entry per wire method: routing and capability advertisement cannot drift apart.
    private sealed record MethodEntry(
        string CapabilityKey,
        bool Enabled,
        Func<JsonRpcRequest, CancellationToken, Task<object?>>? Handler);

    /// <summary>Creates the service.</summary>
    public InspectorService(
        AvaloniaCompat compat, NodeRegistry nodes, IRootsProvider roots,
        TopLevelJournal journal, UiDispatcher dispatcher)
    {
        _compat = compat ?? throw new ArgumentNullException(nameof(compat));
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(journal);
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

        _tree = new TreeService(nodes, roots);
        _properties = new PropertyService(nodes);
        _styles = new StyleService(nodes, _compat.GetAppliedStyleFrames);
        _bindings = new BindingDiagnosticsService(nodes, _compat.GetBindingInfo);
        _resources = new ResourceService(nodes);
        _screenshots = new ScreenshotService(nodes, roots);
        _pseudoClasses = new PseudoClassService(nodes);
        _input = new InputService(nodes, roots, _compat);
        _actions = new ActionService(nodes);
        _assets = new AssetService();
        _observation = new ObservationService(nodes, roots, journal, _tree);
        _waitFor = new WaitForService(nodes, roots, _properties);
        _coordinates = new CoordinateService(nodes, roots);

        var compatCapabilities = _compat.Capabilities;
        _methods = new Dictionary<string, MethodEntry>(StringComparer.Ordinal)
        {
            [ProtocolMethods.GetTree] = new("tree", true, (request, ct) => RunOnUiThread<object?>(
                () => _tree.GetTree(JsonRpcParams.Deserialize<TreeRequest>(request)), ct)),
            [ProtocolMethods.Search] = new("search", true, (request, ct) => RunOnUiThread<object?>(
                () => _tree.Search(JsonRpcParams.Deserialize<SearchRequest>(request)), ct)),
            [ProtocolMethods.GetAncestors] = new("ancestors", true, (request, ct) => RunOnUiThread<object?>(
                () => _tree.GetAncestors(_tree.Resolve(JsonRpcParams.Deserialize<TargetRequest>(request).Target)), ct)),
            [ProtocolMethods.GetProps] = new("props", true, (request, ct) => RunOnUiThread<object?>(
                () => { var value = JsonRpcParams.Deserialize<PropsRequest>(request); return _properties.GetProps(value with { Ref = _tree.Resolve(value.Target) }); }, ct)),
            [ProtocolMethods.SetProp] = new("set-prop", true, (request, ct) =>
                RunObserved<SetPropRequest, SetPropResult>(
                    request, r => r.Observe,
                    r => r with { Ref = _tree.Resolve(r.Target) },
                    r => r.Ref,
                    r => _properties.SetProp(r),
                    (result, digest, snapshot, cursor) => result with { Digest = digest, Snapshot = snapshot, FailureCursor = cursor },
                    ct)),
            [ProtocolMethods.GetStyles] = compatCapabilities.StyleDiagnostics
                ? new("styles", true, (request, ct) => RunOnUiThread<object?>(
                    () => _styles.GetStyles(_tree.Resolve(JsonRpcParams.Deserialize<TargetRequest>(request).Target)), ct))
                : Disabled("styles"),
            [ProtocolMethods.GetBindings] = compatCapabilities.BindingDiagnostics
                ? new("bindings", true, (request, ct) => RunOnUiThread<object?>(
                    () => _bindings.GetBindings(_tree.Resolve(JsonRpcParams.Deserialize<TargetRequest>(request).Target)), ct))
                : Disabled("bindings"),
            [ProtocolMethods.GetFailures] = new("failures", true, (request, _) =>
                Task.FromResult<object?>(ReadFailures(request))),
            [ProtocolMethods.GetResources] = new("resources", true, (request, ct) => RunOnUiThread<object?>(
                () => { var value = JsonRpcParams.Deserialize<ResourcesRequest>(request); return _resources.GetResources(value with { Ref = ResolveOptional(value.Target) }); }, ct)),
            [ProtocolMethods.Screenshot] = new("screenshot", true, (request, ct) => RunOnUiThread<object?>(
                () => _screenshots.Capture(JsonRpcParams.Deserialize<ScreenshotRequest>(request)), ct)),
            [ProtocolMethods.WaitFor] = new("wait-for", true, (request, ct) =>
                WaitForAsync(JsonRpcParams.Deserialize<WaitForRequest>(request), ct)),
            [ProtocolMethods.HitTest] = new("hit-test", true, (request, ct) => RunOnUiThread<object?>(
                () => _coordinates.HitTest(JsonRpcParams.Deserialize<HitTestRequest>(request)), ct)),
            [ProtocolMethods.GetPseudoClasses] = new("pseudo-classes", true, (request, ct) => RunOnUiThread<object?>(
                () => _pseudoClasses.GetPseudoClasses(_tree.Resolve(JsonRpcParams.Deserialize<TargetRequest>(request).Target)), ct)),
            [ProtocolMethods.PseudoClass] = new("pseudo-class", true, (request, ct) =>
                RunObserved<PseudoClassRequest, PseudoClassResult>(
                    request, r => r.Observe,
                    r => r with { Ref = _tree.Resolve(r.Target) },
                    r => r.Ref,
                    r => _pseudoClasses.Set(r),
                    (result, digest, snapshot, cursor) => result with { Digest = digest, Snapshot = snapshot, FailureCursor = cursor },
                    ct)),
            [ProtocolMethods.Input] = new("input", true, (request, ct) =>
                RunObservedAsync<InputRequest, InputResult>(
                    request, r => r.Observe,
                    r => r with { Ref = ResolveOptional(r.Target) },
                    r => r.Ref,
                    r => _input.InputAsync(r),
                    (result, digest, snapshot, cursor) => result with { Digest = digest, Snapshot = snapshot, FailureCursor = cursor },
                    ct)),
            [ProtocolMethods.InvokeAction] = new("action", true, (request, ct) =>
                RunObserved<ActionRequest, ActionResult>(
                    request, r => r.Observe,
                    r => r with { Ref = _tree.Resolve(r.Target) },
                    r => r.Ref,
                    r => _actions.InvokeAction(r),
                    (result, digest, snapshot, cursor) => result with { Digest = digest, Snapshot = snapshot, FailureCursor = cursor },
                    ct)),
            // UI-thread dispatched like everything else: AssetLoader's assembly-name cache is an
            // unsynchronized Dictionary shared with the app's own UI-thread asset loads - a
            // background-thread call would race it.
            [ProtocolMethods.GetAssets] = new("assets", true, (request, ct) => RunOnUiThread<object?>(
                () => _assets.GetAssets(), ct)),
            [ProtocolMethods.OpenAsset] = new("open-asset", true, (request, ct) => RunOnUiThread<object?>(
                () => _assets.OpenAsset(JsonRpcParams.Deserialize<OpenAssetRequest>(request)), ct)),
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

    /// <inheritdoc />
    public IDisposable BeginAttachment()
    {
        LazyAttachmentMonitor monitor;
        lock (_failureMonitorGate)
        {
            _failureMonitor?.Dispose();
            _failures.BeginAttachment();
            monitor = new LazyAttachmentMonitor(() => AvaloniaFailureMonitor.Start(_failures));
            _failureMonitor = monitor;
        }

        return new Subscription(() => EndAttachment(monitor));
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
        tools["props.sourceLocation"] = true;
        tools["input-raw"] = compatCapabilities.RawInput;
        tools["input-routed"] = tools["input"];
        tools["action.command"] = true;
        tools["observe"] = true;
        tools["screenshot.nodeMap"] = true;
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
            if (!entry.Enabled)
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.UnsupportedCapability,
                    $"Capability '{entry.CapabilityKey}' is unavailable.");
            }

            return entry.Handler!(request, cancellationToken);
        }

        throw new InspectorRpcException(
            InspectorErrorCode.MethodNotFound, $"Unknown method '{request.Method}'.");
    }

    private static MethodEntry Disabled(string capabilityKey)
        => new(capabilityKey, Enabled: false, Handler: null);

    private Task<T> RunOnUiThread<T>(Func<T> operation, CancellationToken cancellationToken)
        => _dispatcher.RunAsync(operation, timeout: null, cancellationToken);

    private NodeRef? ResolveOptional(TargetDto? target)
        => target is null ? null : _tree.Resolve(target);

    private FailuresResult ReadFailures(JsonRpcRequest request)
    {
        EnsureFailureMonitorStarted();
        return _failures.Read(JsonRpcParams.Deserialize<FailuresRequest>(request));
    }

    private void EnsureFailureMonitorStarted()
    {
        LazyAttachmentMonitor? monitor;
        lock (_failureMonitorGate)
        {
            monitor = _failureMonitor;
        }
        monitor?.EnsureStarted();
    }

    private void EndAttachment(LazyAttachmentMonitor monitor)
    {
        lock (_failureMonitorGate)
        {
            if (ReferenceEquals(_failureMonitor, monitor))
            {
                _failureMonitor = null;
            }
        }
        monitor.Dispose();
    }

    private async Task<object?> WaitForAsync(
        WaitForRequest request,
        CancellationToken cancellationToken)
        => await _waitCoordinator.RunAsync(
            request,
            (remaining, includeCandidates, probeCancellation) => _dispatcher.RunAsync(
                () => _waitFor.Probe(request, includeCandidates), remaining, probeCancellation),
            cancellationToken)
            .ConfigureAwait(false);

    /// <summary>Dispatches one mutating method under the observe cycle; settle time adds to the timeout budget.</summary>
    // Settle rides on top of, not within, the budget: otherwise a long settle would eat the
    // whole budget and misreport outcome-indeterminate.
    private Task<object?> RunObserved<TRequest, TResult>(
        JsonRpcRequest request,
        Func<TRequest, ObserveOptionsDto?> observe,
        Func<TRequest, TRequest> resolve,
        Func<TRequest, NodeRef?> scope,
        Func<TRequest, TResult> mutate,
        Func<TResult, ChangeDigestDto?, ObservedSnapshotDto?, FailureCursorDto, TResult> attach,
        CancellationToken cancellationToken) where TRequest : new()
        => RunObservedAsync(request, observe, resolve, scope,
            r => Task.FromResult(mutate(r)), attach, cancellationToken);

    private Task<object?> RunObservedAsync<TRequest, TResult>(
        JsonRpcRequest request,
        Func<TRequest, ObserveOptionsDto?> observe,
        Func<TRequest, TRequest> resolve,
        Func<TRequest, NodeRef?> scope,
        Func<TRequest, Task<TResult>> mutate,
        Func<TResult, ChangeDigestDto?, ObservedSnapshotDto?, FailureCursorDto, TResult> attach,
        CancellationToken cancellationToken) where TRequest : new()
    {
        var typed = JsonRpcParams.Deserialize<TRequest>(request);
        var options = observe(typed);
        var timeout = UiDispatcher.DefaultTimeout
            + TimeSpan.FromMilliseconds(ProtocolObserveRules.EffectiveSettleMs(options));

        return _dispatcher.RunAsync<object?>(async () =>
        {
            var resolved = resolve(typed);
            EnsureFailureMonitorStarted();
            var failureCursor = _failures.Cursor;
            var (result, digest, snapshot) =
                await _observation.RunObservedAsync(options, scope(resolved), () => mutate(resolved));
            return attach(result, digest, snapshot, failureCursor);
        }, timeout, cancellationToken);
    }
}
