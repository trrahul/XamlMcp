using System.Reflection;
using System.Text.Json;
using System.Windows;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Assets;
using XamlMcp.Wpf.Dispatch;
using XamlMcp.Wpf.Diagnostics;
using XamlMcp.Wpf.Interaction;
using XamlMcp.Wpf.Nodes;
using XamlMcp.Wpf.Observation;
using XamlMcp.Wpf.Values;

namespace XamlMcp.Wpf;

/// <summary>Capability-gated JSON-RPC endpoint for the in-process WPF agent.</summary>
public sealed class WpfInspectorEndpoint : IAgentEndpoint, IAttachmentScopedEndpoint
{
    private readonly WpfDispatcher _dispatcher;
    private readonly WpfTreeService _tree;
    private readonly WpfPropertyService _properties;
    private readonly WpfStyleService _styles;
    private readonly WpfBindingDiagnosticsService _bindings;
    private readonly WpfResourceService _resources;
    private readonly WpfScreenshotService _screenshots;
    private readonly WpfAssetService _assets;
    private readonly WpfInputService _input;
    private readonly WpfActionService _actions;
    private readonly WpfObservationService _observation;
    private readonly WpfWaitForService _waitFor;
    private readonly WpfCoordinateService _coordinates;
    private readonly WaitForCoordinator _waitCoordinator = new();
    private readonly FailureJournal _failures = new();
    private readonly object _failureMonitorGate = new();
    private LazyAttachmentMonitor? _failureMonitor;
    private readonly IReadOnlyDictionary<string, MethodEntry> _methods;

    private sealed record MethodEntry(
        string CapabilityKey,
        bool Enabled,
        Func<JsonRpcRequest, CancellationToken, Task<object?>>? Handler);

    /// <summary>Creates the capability-gated WPF endpoint for one attachment dispatcher.</summary>
    public WpfInspectorEndpoint(
        WpfDispatcher dispatcher,
        IWpfRootsProvider? roots = null,
        WpfAssetService? assets = null,
        WpfTopLevelJournal? journal = null)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        var nodes = new WpfNodeRegistry();
        var effectiveRoots = roots ?? EmptyRoots.Instance;
        _tree = new WpfTreeService(nodes, effectiveRoots);
        _properties = new WpfPropertyService(nodes);
        _styles = new WpfStyleService(nodes);
        _bindings = new WpfBindingDiagnosticsService(nodes);
        _resources = new WpfResourceService(nodes);
        _screenshots = new WpfScreenshotService(nodes, effectiveRoots);
        _assets = assets ?? new WpfAssetService();
        _input = new WpfInputService(nodes, effectiveRoots);
        _actions = new WpfActionService(nodes);
        _observation = new WpfObservationService(
            nodes,
            effectiveRoots,
            journal ?? new WpfTopLevelJournal(),
            _tree);
        _waitFor = new WpfWaitForService(nodes, effectiveRoots, _properties);
        _coordinates = new WpfCoordinateService(nodes, effectiveRoots);
        _methods = new Dictionary<string, MethodEntry>(StringComparer.Ordinal)
        {
            [ProtocolMethods.GetTree] = Enabled("tree", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _tree.GetTree(JsonRpcParams.Deserialize<TreeRequest>(request)),
                    cancellationToken: cancellationToken)),
            [ProtocolMethods.Search] = Enabled("search", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _tree.Search(JsonRpcParams.Deserialize<SearchRequest>(request)),
                    cancellationToken: cancellationToken)),
            [ProtocolMethods.GetAncestors] = Enabled("ancestors", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _tree.GetAncestors(_tree.Resolve(JsonRpcParams.Deserialize<TargetRequest>(request).Target)),
                    cancellationToken: cancellationToken)),
            [ProtocolMethods.GetProps] = Enabled("props", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => { var value = JsonRpcParams.Deserialize<PropsRequest>(request); return _properties.GetProps(value with { Ref = _tree.Resolve(value.Target) }); },
                    cancellationToken: cancellationToken)),
            [ProtocolMethods.SetProp] = Enabled("set-prop", (request, cancellationToken) =>
            {
                var parameters = JsonRpcParams.Deserialize<SetPropRequest>(request);
                return _dispatcher.RunAsync<object?>(
                    () => ObservedSetProp(parameters),
                    timeout: ObservedTimeout(parameters.Observe),
                    cancellationToken: cancellationToken);
            }),
            [ProtocolMethods.GetStyles] = Enabled("styles", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _styles.GetStyles(_tree.Resolve(JsonRpcParams.Deserialize<TargetRequest>(request).Target)),
                    cancellationToken: cancellationToken)),
            [ProtocolMethods.GetBindings] = Enabled("bindings", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _bindings.GetBindings(_tree.Resolve(JsonRpcParams.Deserialize<TargetRequest>(request).Target)),
                    cancellationToken: cancellationToken)),
            [ProtocolMethods.GetResources] = Enabled("resources", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => { var value = JsonRpcParams.Deserialize<ResourcesRequest>(request); return _resources.GetResources(value with { Ref = ResolveOptional(value.Target) }); },
                    cancellationToken: cancellationToken)),
            [ProtocolMethods.Screenshot] = Enabled("screenshot", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _screenshots.Capture(JsonRpcParams.Deserialize<ScreenshotRequest>(request)),
                    cancellationToken: cancellationToken)),
            [ProtocolMethods.GetFailures] = Enabled("failures", (request, _) =>
                Task.FromResult<object?>(ReadFailures(request))),
            [ProtocolMethods.WaitFor] = Enabled("wait-for", (request, cancellationToken) =>
                WaitForAsync(JsonRpcParams.Deserialize<WaitForRequest>(request), cancellationToken)),
            [ProtocolMethods.HitTest] = Enabled("hit-test", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _coordinates.HitTest(JsonRpcParams.Deserialize<HitTestRequest>(request)),
                    cancellationToken: cancellationToken)),
            [ProtocolMethods.GetPseudoClasses] = Disabled("pseudo-classes"),
            [ProtocolMethods.PseudoClass] = Disabled("pseudo-class"),
            [ProtocolMethods.Input] = Enabled("input", (request, cancellationToken) =>
            {
                var parameters = JsonRpcParams.Deserialize<InputRequest>(request);
                return _dispatcher.RunAsync<object?>(
                    () => ObservedInput(parameters),
                    timeout: ObservedTimeout(parameters.Observe),
                    cancellationToken: cancellationToken);
            }),
            [ProtocolMethods.InvokeAction] = Enabled("action", (request, cancellationToken) =>
            {
                var parameters = JsonRpcParams.Deserialize<ActionRequest>(request);
                return _dispatcher.RunAsync<object?>(
                    () => ObservedAction(parameters),
                    timeout: ObservedTimeout(parameters.Observe),
                    cancellationToken: cancellationToken);
            }),
            [ProtocolMethods.GetAssets] = Enabled("assets", (_, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    _assets.GetAssets,
                    cancellationToken: cancellationToken)),
            [ProtocolMethods.OpenAsset] = Enabled("open-asset", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _assets.OpenAsset(JsonRpcParams.Deserialize<OpenAssetRequest>(request)),
                    cancellationToken: cancellationToken)),
        };
    }

    /// <inheritdoc />
    public CapabilitiesDto BuildCapabilities()
    {
        var tools = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var entry in _methods.Values)
        {
            tools[entry.CapabilityKey] = entry.Enabled;
        }

        tools["search.styleClass"] = false;
        tools["search.pseudoClass"] = false;
        tools["input-raw"] = false;
        tools["input-routed"] = tools["input"];
        tools["action.command"] = true;
        tools["observe"] = true;
        tools["screenshot.nodeMap"] = true;
        tools["props.sourceLocation"] = false;

        return new CapabilitiesDto(
            Product: "XamlMcp.Wpf",
            ProductVersion: typeof(WpfInspectorEndpoint).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? "0.0.0",
            ProtocolVersion: ProtocolInfo.ProtocolVersion,
            FrameworkId: "wpf",
            FrameworkVersion: typeof(Application).Assembly.GetName().Version?.ToString() ?? "unknown",
            Tools: tools);
    }

    /// <inheritdoc />
    public IDisposable BeginAttachment()
    {
        LazyAttachmentMonitor monitor;
        lock (_failureMonitorGate)
        {
            _failureMonitor?.Dispose();
            _failures.BeginAttachment();
            monitor = new LazyAttachmentMonitor(
                () => WpfFailureMonitor.Start(_failures, _dispatcher.NativeDispatcher));
            _failureMonitor = monitor;
        }

        return new Subscription(() => EndAttachment(monitor));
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

        if (!entry.Enabled)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.UnsupportedCapability,
                $"WPF capability '{entry.CapabilityKey}' is unavailable.");
        }

        return entry.Handler!(request, cancellationToken);
    }

    private static MethodEntry Disabled(string capabilityKey)
        => new(capabilityKey, Enabled: false, Handler: null);

    private static MethodEntry Enabled(
        string capabilityKey,
        Func<JsonRpcRequest, CancellationToken, Task<object?>> handler)
        => new(capabilityKey, Enabled: true, handler);

    private Task<object?> ObservedSetProp(SetPropRequest request)
    {
        request = request with { Ref = _tree.Resolve(request.Target) };
        return RunObserved(
            request.Observe,
            request.Ref,
            () => _properties.SetProp(request),
            (result, digest, snapshot, cursor) => result with { Digest = digest, Snapshot = snapshot, FailureCursor = cursor });
    }

    private Task<object?> ObservedInput(InputRequest request)
    {
        request = request with { Ref = ResolveOptional(request.Target) };
        return RunObserved(
            request.Observe,
            request.Ref,
            () => _input.Input(request),
            (result, digest, snapshot, cursor) => result with { Digest = digest, Snapshot = snapshot, FailureCursor = cursor });
    }

    private Task<object?> ObservedAction(ActionRequest request)
    {
        request = request with { Ref = _tree.Resolve(request.Target) };
        return RunObserved(
            request.Observe,
            request.Ref,
            () => _actions.InvokeAction(request),
            (result, digest, snapshot, cursor) => result with { Digest = digest, Snapshot = snapshot, FailureCursor = cursor });
    }

    private NodeRef? ResolveOptional(TargetDto? target) => target is null ? null : _tree.Resolve(target);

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

    private async Task<object?> RunObserved<TResult>(
        ObserveOptionsDto? options,
        NodeRef? scope,
        Func<TResult> mutate,
        Func<TResult, ChangeDigestDto?, ObservedSnapshotDto?, FailureCursorDto, TResult> attach)
    {
        EnsureFailureMonitorStarted();
        var failureCursor = _failures.Cursor;
        var observed = await _observation.RunObservedAsync(options, scope, mutate);
        return attach(observed.Result, observed.Digest, observed.Snapshot, failureCursor);
    }

    private static TimeSpan ObservedTimeout(ObserveOptionsDto? options)
        => WpfDispatcher.DefaultTimeout
            + TimeSpan.FromMilliseconds(ProtocolObserveRules.EffectiveSettleMs(options));

    private sealed class EmptyRoots : IWpfRootsProvider
    {
        public static readonly EmptyRoots Instance = new();
        public IReadOnlyList<DependencyObject> GetRoots() => [];
    }
}
