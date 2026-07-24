using System.Text.Json;
using System.Text.Json.Serialization;

namespace XamlMcp.Driver.Contracts;

/// <summary>Compact camelCase JSON for the typed IDriverHost results, serialized once at the MCP tool boundary.</summary>
public static class DriverJson
{
    // Mirrors XamlMcp.Protocol.InspectorJson.Options (the project wire profile) without a
    // Protocol reference: camelCase, string enums, nulls omitted.
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
}
