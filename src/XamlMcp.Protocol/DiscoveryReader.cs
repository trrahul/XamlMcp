using System.Text.Json;

namespace XamlMcp.Protocol;

/// <summary>
/// Version-guarded discovery-file parsing (amendment A1). A version field inside a DTO cannot
/// guard that DTO's own deserialization, so the schema version is probed on a JsonDocument
/// first; unknown-version, malformed, or incomplete content yields null (callers skip/prune).
/// </summary>
public static class DiscoveryReader
{
    /// <summary>The parsed instance, or null if the JSON is malformed, not the current schema,
    /// or missing required fields.</summary>
    public static DiscoveryInstanceDto? TryRead(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var property = InspectorJson.Options.PropertyNamingPolicy!
                .ConvertName(nameof(DiscoveryInstanceDto.SchemaVersion));
            if (!document.RootElement.TryGetProperty(property, out var version)
                || version.ValueKind != JsonValueKind.Number
                || !version.TryGetInt32(out var schemaVersion)
                || schemaVersion != ProtocolInfo.DiscoverySchemaVersion)
            {
                return null;
            }

            var instance = document.RootElement.Deserialize<DiscoveryInstanceDto>(InspectorJson.Options);

            // Constructor nullability is not schema validation: {"schemaVersion":1} alone
            // deserializes into a DTO of nulls/defaults, which no caller can use.
            return instance is { Pid: > 0, PipeName.Length: > 0, Token.Length: > 0, ProcessName.Length: > 0 }
                ? instance
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
