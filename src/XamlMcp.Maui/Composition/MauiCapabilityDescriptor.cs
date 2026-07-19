using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Maui.Composition;

/// <summary>Single source for one capability flag and its optional executable route.</summary>
internal sealed record MauiCapabilityDescriptor(
    string CapabilityKey,
    string? Method,
    bool Enabled,
    Func<JsonRpcRequest, CancellationToken, Task<object?>>? Handler);
