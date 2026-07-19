using System.Text.Json;

namespace XamlMcp.Server.Android;

/// <summary>Validated private rendezvous data emitted by one Android app process.</summary>
internal sealed record AndroidAgentDescriptor(
    int SchemaVersion,
    int DevicePort,
    int DevicePid,
    string ProcessStartMarker,
    DateTime StartedUtc,
    string FrameworkId,
    string FrameworkVersion,
    string Token)
{
    public const int CurrentSchemaVersion = 1;
    public const int MaxJsonCharacters = 16 * 1024;

    public static AndroidAgentDescriptor Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaxJsonCharacters)
        {
            throw Malformed();
        }

        DescriptorDto? value;
        try
        {
            value = JsonSerializer.Deserialize<DescriptorDto>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
            });
        }
        catch (JsonException)
        {
            throw Malformed();
        }

        if (value is null
            || value.SchemaVersion != CurrentSchemaVersion
            || value.DevicePort is < 1 or > 65535
            || value.DevicePid <= 0
            || !ulong.TryParse(value.ProcessStartMarker, out _)
            || value.StartedUtc == default
            || !IsSafeMetadata(value.FrameworkId)
            || !IsSafeMetadata(value.FrameworkVersion)
            || !IsValidToken(value.Token))
        {
            throw Malformed();
        }

        return new AndroidAgentDescriptor(
            value.SchemaVersion,
            value.DevicePort,
            value.DevicePid,
            value.ProcessStartMarker!,
            value.StartedUtc.ToUniversalTime(),
            value.FrameworkId!,
            value.FrameworkVersion!,
            value.Token!);
    }

    public static string ParseProcessStartMarker(string stat)
    {
        if (string.IsNullOrWhiteSpace(stat) || stat.Length > 4096)
        {
            throw new FormatException("The Android process record is malformed.");
        }
        var commandEnd = stat.LastIndexOf(')');
        if (commandEnd < 1 || commandEnd + 2 >= stat.Length)
        {
            throw new FormatException("The Android process record is malformed.");
        }
        var tail = stat[(commandEnd + 1)..].Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tail.Length <= 19 || !ulong.TryParse(tail[19], out _))
        {
            throw new FormatException("The Android process record is malformed.");
        }
        return tail[19];
    }

    private static bool IsSafeMetadata(string? value)
        => !string.IsNullOrWhiteSpace(value)
            && value.Length <= 128
            && !value.Any(char.IsControl);

    private static bool IsValidToken(string? token)
    {
        if (token is not { Length: 43 }
            || token.Any(character => !char.IsAsciiLetterOrDigit(character)
                && character is not '-' and not '_'))
        {
            return false;
        }
        try
        {
            var decoded = Convert.FromBase64String(
                token.Replace('-', '+').Replace('_', '/') + "=");
            return decoded.Length == 32;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static FormatException Malformed()
        => new("The Android agent descriptor is malformed or unsupported.");

    private sealed record DescriptorDto(
        int SchemaVersion,
        int DevicePort,
        int DevicePid,
        string? ProcessStartMarker,
        DateTime StartedUtc,
        string? FrameworkId,
        string? FrameworkVersion,
        string? Token);
}
