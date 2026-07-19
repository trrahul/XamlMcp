using System.Collections.Frozen;
using System.Reflection;
using Microsoft.UI.Xaml;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.WinUI;

/// <summary>Capability-gated JSON-RPC endpoint for one WinUI session.</summary>
public sealed class WinUiInspectorEndpoint : IAgentEndpoint
{
    private readonly FrozenDictionary<string, MethodEntry> _methods;

    /// <summary>Creates the endpoint with production services disabled until their slices are composed.</summary>
    public WinUiInspectorEndpoint()
    {
        _methods = new Dictionary<string, MethodEntry>(StringComparer.Ordinal)
        {
            ["getTree"] = Disabled("tree"),
            ["search"] = Disabled("search"),
            ["getAncestors"] = Disabled("ancestors"),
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

    private sealed record MethodEntry(
        string CapabilityKey,
        bool Enabled,
        Func<JsonRpcRequest, CancellationToken, Task<object?>>? Handler);
}
