using System.Reflection;
using System.Text.Json;
using System.Windows;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Assets;
using XamlMcp.Wpf.Dispatch;
using XamlMcp.Wpf.Interaction;
using XamlMcp.Wpf.Nodes;
using XamlMcp.Wpf.Values;

namespace XamlMcp.Wpf;

/// <summary>Capability-gated JSON-RPC endpoint for the in-process WPF agent.</summary>
public sealed class WpfInspectorEndpoint : IAgentEndpoint
{
    private readonly WpfDispatcher _dispatcher;
    private readonly WpfTreeService _tree;
    private readonly WpfPropertyService _properties;
    private readonly WpfStyleService _styles;
    private readonly WpfResourceService _resources;
    private readonly WpfScreenshotService _screenshots;
    private readonly WpfAssetService _assets;
    private readonly WpfInputService _input;
    private readonly WpfActionService _actions;
    private readonly IReadOnlyDictionary<string, MethodEntry> _methods;

    private sealed record MethodEntry(
        string CapabilityKey,
        bool Enabled,
        Func<JsonRpcRequest, CancellationToken, Task<object?>> Handler);

    /// <summary>Creates the capability-gated WPF endpoint for one attachment dispatcher.</summary>
    public WpfInspectorEndpoint(
        WpfDispatcher dispatcher,
        IWpfRootsProvider? roots = null,
        WpfAssetService? assets = null)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        var nodes = new WpfNodeRegistry();
        var effectiveRoots = roots ?? EmptyRoots.Instance;
        _tree = new WpfTreeService(nodes, effectiveRoots);
        _properties = new WpfPropertyService(nodes);
        _styles = new WpfStyleService(nodes);
        _resources = new WpfResourceService(nodes);
        _screenshots = new WpfScreenshotService(nodes, effectiveRoots);
        _assets = assets ?? new WpfAssetService();
        _input = new WpfInputService(nodes, effectiveRoots);
        _actions = new WpfActionService(nodes);
        _methods = new Dictionary<string, MethodEntry>(StringComparer.Ordinal)
        {
            ["getTree"] = Enabled("tree", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _tree.GetTree(Params<TreeRequest>(request)),
                    cancellationToken: cancellationToken)),
            ["search"] = Enabled("search", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _tree.Search(Params<SearchRequest>(request)),
                    cancellationToken: cancellationToken)),
            ["getAncestors"] = Enabled("ancestors", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _tree.GetAncestors(Params<NodeRef>(request)),
                    cancellationToken: cancellationToken)),
            ["getProps"] = Enabled("props", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _properties.GetProps(Params<PropsRequest>(request)),
                    cancellationToken: cancellationToken)),
            ["setProp"] = Enabled("set-prop", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _properties.SetProp(Params<SetPropRequest>(request)),
                    cancellationToken: cancellationToken)),
            ["getStyles"] = Enabled("styles", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _styles.GetStyles(Params<NodeRef>(request)),
                    cancellationToken: cancellationToken)),
            ["getResources"] = Enabled("resources", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _resources.GetResources(Params<ResourcesRequest>(request)),
                    cancellationToken: cancellationToken)),
            ["screenshot"] = Enabled("screenshot", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _screenshots.Capture(Params<ScreenshotRequest>(request)),
                    cancellationToken: cancellationToken)),
            ["pseudoClass"] = Disabled("pseudo-class"),
            ["input"] = Enabled("input", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _input.Input(Params<InputRequest>(request)),
                    cancellationToken: cancellationToken)),
            ["invokeAction"] = Enabled("action", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _actions.InvokeAction(Params<ActionRequest>(request)),
                    cancellationToken: cancellationToken)),
            ["getAssets"] = Enabled("assets", (_, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    _assets.GetAssets,
                    cancellationToken: cancellationToken)),
            ["openAsset"] = Enabled("open-asset", (request, cancellationToken) =>
                _dispatcher.RunAsync<object?>(
                    () => _assets.OpenAsset(Params<OpenAssetRequest>(request)),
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
        tools["action.command"] = true;
        tools["observe"] = false;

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
    public Task<object?> HandleAsync(JsonRpcRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Method == "getCapabilities")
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

        return entry.Handler(request, cancellationToken);
    }

    private MethodEntry Disabled(string capabilityKey)
        => new(
            capabilityKey,
            Enabled: false,
            (request, cancellationToken) => _dispatcher.RunAsync<object?>(
                () => throw new InspectorRpcException(
                    InspectorErrorCode.UnsupportedCapability,
                    $"WPF capability '{capabilityKey}' is unavailable."),
                cancellationToken: cancellationToken));

    private static MethodEntry Enabled(
        string capabilityKey,
        Func<JsonRpcRequest, CancellationToken, Task<object?>> handler)
        => new(capabilityKey, Enabled: true, handler);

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

    private sealed class EmptyRoots : IWpfRootsProvider
    {
        public static readonly EmptyRoots Instance = new();
        public IReadOnlyList<DependencyObject> GetRoots() => [];
    }
}
