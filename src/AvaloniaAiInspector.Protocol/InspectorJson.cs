using System.Text.Json;
using System.Text.Json.Serialization;

namespace AvaloniaAiInspector.Protocol;

/// <summary>The single serialization profile for the wire (camelCase, string enums, nulls omitted).</summary>
public static class InspectorJson
{
    /// <summary>Shared, immutable options; use for every protocol (de)serialization.</summary>
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };
}
