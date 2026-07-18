using System.Text.Json;
using XamlMcp.Protocol;

namespace XamlMcp.Tests.Mcp;

/// <summary>A unique temp directory for discovery-file tests; deleted recursively on Dispose.</summary>
internal sealed class TempDiscoveryDirectory : IDisposable
{
    public string Path { get; }

    public TempDiscoveryDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xamlmcp-tests", System.IO.Path.GetRandomFileName());
        Directory.CreateDirectory(Path);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }
}

internal static class McpTestSupport
{
    public static CapabilitiesDto SampleCapabilities(int protocolVersion = ProtocolInfo.ProtocolVersion) => new(
        Product: "XamlMcp.Avalonia",
        ProductVersion: "0.1.0",
        ProtocolVersion: protocolVersion,
        FrameworkId: "avalonia",
        FrameworkVersion: "11.3.18",
        Tools: new Dictionary<string, bool> { ["tree"] = true, ["styles"] = false });

    public static void WriteInstance(string directory, DiscoveryInstanceDto instance, int? fileNamePid = null)
        => File.WriteAllText(
            Path.Combine(directory, $"{fileNamePid ?? instance.Pid}.json"),
            JsonSerializer.Serialize(instance, InspectorJson.Options));
}
