using System.Collections.Frozen;
using System.Reflection;
using System.Text.Json;
using Microsoft.Maui.Controls;
using XamlMcp.Agent.Hosting;
using XamlMcp.Maui.Dispatch;
using XamlMcp.Maui.Nodes;
using XamlMcp.Maui.Values;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Maui;

/// <summary>Capability-gated JSON-RPC endpoint for MAUI logical nodes.</summary>
public sealed class MauiInspectorEndpoint : IAgentEndpoint
{
    private readonly MauiDispatcher _dispatcher;
    private readonly MauiTreeService _tree;
    private readonly MauiPropertyService _properties;
    private readonly MauiResourceService _resources;
    private readonly MauiCommandService _commands;
    private readonly FrozenDictionary<string, MethodEntry> _methods;

    /// <summary>Creates the Windows-first logical endpoint.</summary>
    public MauiInspectorEndpoint(
        MauiDispatcher dispatcher,
        IMauiRootsProvider roots,
        Func<ResourceDictionary?>? applicationResources = null)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        ArgumentNullException.ThrowIfNull(roots);
        var nodes = new MauiNodeRegistry();
        _tree = new MauiTreeService(nodes, roots);
        _properties = new MauiPropertyService(nodes);
        _resources = new MauiResourceService(nodes, applicationResources);
        _commands = new MauiCommandService(nodes);
        _methods = new Dictionary<string, MethodEntry>(StringComparer.Ordinal)
        {
            ["getTree"] = Enabled("tree", (request, cancellationToken) => Dispatch(
                () => _tree.GetTree(Params<TreeRequest>(request)), cancellationToken)),
            ["search"] = Enabled("search", (request, cancellationToken) => Dispatch(
                () => _tree.Search(Params<SearchRequest>(request)), cancellationToken)),
            ["getAncestors"] = Enabled("ancestors", (request, cancellationToken) => Dispatch(
                () => _tree.GetAncestors(Params<NodeRef>(request)), cancellationToken)),
            ["getProps"] = Enabled("props", (request, cancellationToken) => Dispatch(
                () => _properties.GetProps(Params<PropsRequest>(request)), cancellationToken)),
            ["setProp"] = Enabled("set-prop", HandleSetProp),
            ["getStyles"] = Disabled("styles"),
            ["getResources"] = Enabled("resources", (request, cancellationToken) => Dispatch(
                () => _resources.GetResources(Params<ResourcesRequest>(request)), cancellationToken)),
            ["screenshot"] = Disabled("screenshot"),
            ["pseudoClass"] = Disabled("pseudo-class"),
            ["input"] = Disabled("input"),
            ["invokeAction"] = Enabled("action", HandleAction),
            ["getAssets"] = Disabled("assets"),
            ["openAsset"] = Disabled("open-asset"),
        }.ToFrozenDictionary(StringComparer.Ordinal);
    }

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
        tools["action.command"] = true;
        tools["observe"] = false;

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
                $"MAUI capability '{entry.CapabilityKey}' is unavailable.");
        }
        return entry.Handler(request, cancellationToken);
    }

    private Task<object?> Dispatch(Func<object?> callback, CancellationToken cancellationToken)
        => _dispatcher.RunAsync(callback, cancellationToken: cancellationToken);

    private Task<object?> HandleSetProp(
        JsonRpcRequest request,
        CancellationToken cancellationToken)
    {
        var parameters = Params<SetPropRequest>(request);
        RequireObservationDisabled(parameters.Observe);
        return Dispatch(() => _properties.SetProp(parameters), cancellationToken);
    }

    private Task<object?> HandleAction(
        JsonRpcRequest request,
        CancellationToken cancellationToken)
    {
        var parameters = Params<ActionRequest>(request);
        RequireObservationDisabled(parameters.Observe);
        return Dispatch(() => _commands.InvokeAction(parameters), cancellationToken);
    }

    private static void RequireObservationDisabled(ObserveOptionsDto? options)
    {
        if (options is null || options.Enabled)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.UnsupportedCapability,
                "MAUI observation is unavailable; explicitly disable observation for this mutation.");
        }
    }

    private static MethodEntry Enabled(
        string capabilityKey,
        Func<JsonRpcRequest, CancellationToken, Task<object?>> handler)
        => new(capabilityKey, true, handler);

    private static MethodEntry Disabled(string capabilityKey)
        => new(capabilityKey, false, null);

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
