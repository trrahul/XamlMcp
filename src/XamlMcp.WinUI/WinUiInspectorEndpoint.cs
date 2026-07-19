using System.Collections.Frozen;
using System.Reflection;
using System.Text.Json;
using Microsoft.UI.Xaml;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Dispatch;
using XamlMcp.WinUI.Nodes;
using XamlMcp.WinUI.Windows;

namespace XamlMcp.WinUI;

/// <summary>Capability-gated JSON-RPC endpoint for one WinUI session.</summary>
public sealed class WinUiInspectorEndpoint : IAgentEndpoint
{
    private readonly WinUiDispatcher? _dispatcher;
    private readonly WinUiTreeService? _tree;
    private readonly FrozenDictionary<string, MethodEntry> _methods;

    /// <summary>Creates the endpoint with production services disabled until their slices are composed.</summary>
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
            _tree = new WinUiTreeService(
                new WinUiNodeRegistry(dispatcher.Queue),
                new WinUiPopupRegistry(windows));
        }

        _methods = new Dictionary<string, MethodEntry>(StringComparer.Ordinal)
        {
            ["getTree"] = TreeMethod(
                "tree",
                (request, cancellationToken) => DispatchTree(
                    () => _tree!.GetTree(Params<TreeRequest>(request)),
                    cancellationToken)),
            ["search"] = TreeMethod(
                "search",
                (request, cancellationToken) => DispatchTree(
                    () => _tree!.Search(Params<SearchRequest>(request)),
                    cancellationToken)),
            ["getAncestors"] = TreeMethod(
                "ancestors",
                (request, cancellationToken) => DispatchTree(
                    () => _tree!.GetAncestors(Params<NodeRef>(request)),
                    cancellationToken)),
            ["getProps"] = Disabled("props"),
            ["setProp"] = Disabled("set-prop"),
            ["getStyles"] = Disabled("styles"),
            ["getResources"] = Disabled("resources"),
            ["screenshot"] = Disabled("screenshot"),
            ["pseudoClass"] = Disabled("pseudo-class"),
            ["input"] = Disabled("input"),
            ["invokeAction"] = Disabled("action"),
            ["getAssets"] = Disabled("assets"),
            ["openAsset"] = Disabled("open-asset"),
        }.ToFrozenDictionary(StringComparer.Ordinal);
    }

    private Task<object?> DispatchTree(Func<object?> operation, CancellationToken cancellationToken)
        => _dispatcher!.RunAsync(operation, cancellationToken: cancellationToken);

    private MethodEntry TreeMethod(
        string capabilityKey,
        Func<JsonRpcRequest, CancellationToken, Task<object?>> handler)
        => _tree is null
            ? Disabled(capabilityKey)
            : new MethodEntry(capabilityKey, Enabled: true, handler);

    /// <inheritdoc />
    public CapabilitiesDto BuildCapabilities()
    {
        var tools = _methods.Values.ToDictionary(
            entry => entry.CapabilityKey,
            entry => entry.Enabled,
            StringComparer.Ordinal);
        tools["search.styleClass"] = false;
        tools["search.pseudoClass"] = false;
        tools["input-raw"] = false;
        tools["action.command"] = false;
        tools["observe"] = false;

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
        catch (JsonException exception)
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
