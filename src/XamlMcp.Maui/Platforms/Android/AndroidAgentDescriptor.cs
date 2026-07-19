using System.Security.Cryptography;

namespace XamlMcp.Maui.Platforms.Android;

/// <summary>Private app-side rendezvous data read only through debuggable-package run-as.</summary>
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

    public static AndroidAgentDescriptor Create(
        int devicePort,
        int devicePid,
        string processStartMarker,
        string frameworkId,
        string frameworkVersion)
    {
        if (devicePort is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(devicePort));
        }
        if (devicePid <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(devicePid));
        }
        ArgumentException.ThrowIfNullOrEmpty(processStartMarker);
        ArgumentException.ThrowIfNullOrEmpty(frameworkId);
        ArgumentException.ThrowIfNullOrEmpty(frameworkVersion);

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        return new AndroidAgentDescriptor(
            CurrentSchemaVersion,
            devicePort,
            devicePid,
            processStartMarker,
            DateTime.UtcNow,
            frameworkId,
            frameworkVersion,
            token);
    }

    public static string ReadCurrentProcessStartMarker()
        => ParseProcessStartMarker(File.ReadAllText("/proc/self/stat"));

    public static string ParseProcessStartMarker(string stat)
    {
        ArgumentNullException.ThrowIfNull(stat);
        var commandEnd = stat.LastIndexOf(')');
        if (commandEnd < 1 || commandEnd + 2 >= stat.Length)
        {
            throw new FormatException("The process stat record is malformed.");
        }

        // The first token after the command is field 3 (state); starttime is field 22.
        var tail = stat[(commandEnd + 1)..].Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tail.Length <= 19 || !ulong.TryParse(tail[19], out _))
        {
            throw new FormatException("The process stat record has no valid start marker.");
        }
        return tail[19];
    }
}
