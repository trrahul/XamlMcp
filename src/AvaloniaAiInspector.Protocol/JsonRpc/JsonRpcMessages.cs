using System.Text.Json;
using System.Text.Json.Serialization;

namespace AvaloniaAiInspector.Protocol.JsonRpc;

/// <summary>Incoming JSON-RPC 2.0 request envelope.</summary>
public sealed record JsonRpcRequest
{
    /// <summary>Protocol version marker; always "2.0".</summary>
    [JsonPropertyName("jsonrpc")]
    public string JsonRpc { get; init; } = "2.0";

    /// <summary>Request id (number or string per spec); null for notifications.</summary>
    public JsonElement? Id { get; init; }

    /// <summary>Method name.</summary>
    public string Method { get; init; } = "";

    /// <summary>Raw params; the handler deserializes to its own type.</summary>
    public JsonElement? Params { get; init; }
}

/// <summary>
/// Read-side JSON-RPC 2.0 response envelope, for clients parsing responses. Do not serialize it
/// with <see cref="InspectorJson.Options"/> — global null-omission would drop a required
/// <c>result: null</c> or <c>id: null</c>; the connection writes through dedicated envelopes.
/// </summary>
public sealed record JsonRpcResponse
{
    /// <summary>Protocol version marker; always "2.0".</summary>
    [JsonPropertyName("jsonrpc")]
    public string JsonRpc { get; init; } = "2.0";

    /// <summary>Id of the request being answered.</summary>
    public JsonElement? Id { get; init; }

    /// <summary>Result payload; mutually exclusive with <see cref="Error"/>.</summary>
    public object? Result { get; init; }

    /// <summary>Error payload; mutually exclusive with <see cref="Result"/>.</summary>
    public JsonRpcError? Error { get; init; }
}

/// <summary>JSON-RPC 2.0 error object; application codes come from <see cref="InspectorErrorCode"/>.</summary>
public sealed record JsonRpcError(int Code, string Message, JsonElement? Data = null);

/// <summary>
/// Write-side success envelope. JSON-RPC 2.0 requires <c>result</c> (even when null) and
/// <c>id</c> (even when null) to be present, so both override the profile's null-omission.
/// </summary>
internal sealed record JsonRpcSuccessEnvelope
{
    [JsonPropertyName("jsonrpc")]
    public string JsonRpc { get; init; } = "2.0";

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public JsonElement? Id { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public object? Result { get; init; }
}

/// <summary>Write-side error envelope; <c>id</c> is explicit-null for unparseable requests.</summary>
internal sealed record JsonRpcErrorEnvelope
{
    [JsonPropertyName("jsonrpc")]
    public string JsonRpc { get; init; } = "2.0";

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public JsonElement? Id { get; init; }

    public required JsonRpcError Error { get; init; }
}
