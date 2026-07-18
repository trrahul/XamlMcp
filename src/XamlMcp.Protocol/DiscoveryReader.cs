using System.Text.Json;

namespace XamlMcp.Protocol;

/// <summary>Version-guarded discovery-file parsing; unknown-version or malformed content yields null.</summary>
public static class DiscoveryReader
{
    /// <summary>The parsed instance, or null if malformed, wrong schema version, or missing required fields.</summary>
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
