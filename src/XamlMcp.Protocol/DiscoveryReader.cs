using System.Text.Json;

namespace XamlMcp.Protocol;

/// <summary>
/// Version-guarded discovery-file parsing (amendment A1). A version field inside a DTO cannot
/// guard that DTO's own deserialization, so the schema version is probed on a JsonDocument
/// first; unknown-version or malformed content yields null (callers skip and prune).
/// </summary>
public static class DiscoveryReader
{
    /// <summary>The parsed instance, or null if the JSON is malformed or not the current schema.</summary>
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
                || version.GetInt32() != ProtocolInfo.DiscoverySchemaVersion)
            {
                return null;
            }

            return document.RootElement.Deserialize<DiscoveryInstanceDto>(InspectorJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
