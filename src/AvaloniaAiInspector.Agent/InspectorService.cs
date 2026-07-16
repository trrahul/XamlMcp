using System.Reflection;
using System.Text.Json;
using AvaloniaAiInspector.Agent.Compat;
using AvaloniaAiInspector.Agent.Dispatch;
using AvaloniaAiInspector.Agent.Nodes;
using AvaloniaAiInspector.Protocol;
using AvaloniaAiInspector.Protocol.JsonRpc;

namespace AvaloniaAiInspector.Agent;

/// <summary>
/// Maps wire methods onto the agent services. Wire names: <c>authenticate</c> (handled by the
/// host), <c>getCapabilities</c>, <c>getTree</c>, <c>search</c>, <c>getAncestors</c> — the
/// design §7 RPC column, camelCased. UI-touching methods run through the serialized
/// <see cref="UiDispatcher"/> (§4).
/// </summary>
public sealed class InspectorService
{
    private readonly AvaloniaCompat _compat;
    private readonly TreeService _tree;
    private readonly UiDispatcher _dispatcher;

    /// <summary>Creates the service over the resolved compat layer and tree services.</summary>
    public InspectorService(AvaloniaCompat compat, TreeService tree, UiDispatcher dispatcher)
    {
        _compat = compat ?? throw new ArgumentNullException(nameof(compat));
        _tree = tree ?? throw new ArgumentNullException(nameof(tree));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    /// <summary>Agent self-description for authenticate/getCapabilities (design §5.3).</summary>
    public CapabilitiesDto BuildCapabilities()
    {
        var compatCapabilities = _compat.Capabilities;
        return new CapabilitiesDto(
            Product: "AvaloniaAiInspector",
            ProductVersion: typeof(InspectorService).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0",
            AvaloniaVersion: compatCapabilities.AvaloniaVersion,
            Tools: new Dictionary<string, bool>
            {
                // Implemented in M3; shim-gated flags forwarded from the M2 compat layer.
                // Unimplemented tools are omitted until their milestone lands.
                ["tree"] = true,
                ["search"] = true,
                ["ancestors"] = true,
                ["styles"] = compatCapabilities.StyleDiagnostics,
                ["input-raw"] = compatCapabilities.RawInput,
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
            _ => throw new InspectorRpcException(
                InspectorErrorCode.MethodNotFound, $"Unknown method '{request.Method}'."),
        };

    private Task<T> RunOnUiThread<T>(Func<T> operation, CancellationToken cancellationToken)
        => _dispatcher.RunAsync(operation, timeout: null, cancellationToken);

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
