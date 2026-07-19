using System.Reflection;
using System.Windows;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Dispatch;

namespace XamlMcp.Wpf;

/// <summary>Capability-gated JSON-RPC endpoint for the in-process WPF agent.</summary>
public sealed class WpfInspectorEndpoint : IAgentEndpoint
{
    private readonly WpfDispatcher _dispatcher;
    private readonly IReadOnlyDictionary<string, MethodEntry> _methods;

    private sealed record MethodEntry(
        string CapabilityKey,
        bool Enabled,
        Func<JsonRpcRequest, CancellationToken, Task<object?>> Handler);

    /// <summary>Creates the initial endpoint with every WPF UI route disabled.</summary>
    public WpfInspectorEndpoint(WpfDispatcher dispatcher)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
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
        tools["action.command"] = false;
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
}
