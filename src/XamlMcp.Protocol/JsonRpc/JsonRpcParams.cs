using System.Text.Json;

namespace XamlMcp.Protocol.JsonRpc;

/// <summary>The single Params-deserialization helper shared by every agent's RPC endpoint.</summary>
public static class JsonRpcParams
{
    /// <summary>Deserializes <paramref name="request"/>'s params into T, or returns a default
    /// instance when omitted.</summary>
    /// <exception cref="InspectorRpcException">Params does not deserialize as T.</exception>
    public static T Deserialize<T>(JsonRpcRequest request) where T : new()
    {
        if (request.Params is not { } element)
        {
            return new T();
        }

        try
        {
            return element.Deserialize<T>(InspectorJson.Options) ?? new T();
        }
        catch (Exception exception) when (exception is JsonException
            or InvalidOperationException or NotSupportedException)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"Malformed params for '{request.Method}': {exception.Message}");
        }
    }
}
