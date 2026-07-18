using System.Text.Json;

namespace XamlMcp.Driver;

/// <summary>Compact camelCase JSON for the string-returning IDriverHost surface.</summary>
internal static class DriverJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
}
