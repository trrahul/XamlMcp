using System.Text.Json;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Tests.Protocol;

public class VersioningTests
{
    private static DiscoveryInstanceDto Instance(int schemaVersion = ProtocolInfo.DiscoverySchemaVersion, int pid = 42)
        => new(
            SchemaVersion: schemaVersion, Pid: pid,
            ProcessStartedUtc: DateTime.UtcNow, PipeName: $"xamlmcp.{pid}", Token: "t",
            ProcessName: "App", MainWindowTitle: null, StartedUtc: DateTime.UtcNow,
            FrameworkId: "avalonia", FrameworkVersion: "11.3.18");

    [Fact]
    public void Describing_Mismatch_For_Matching_Version_Should_Return_Null()
        => Assert.Null(ProtocolInfo.DescribeMismatch(ProtocolInfo.ProtocolVersion));

    [Fact]
    public void Describing_Mismatch_For_Older_Agent_Should_Name_Both_Versions_And_Agent_Fix()
    {
        var message = ProtocolInfo.DescribeMismatch(0);
        Assert.NotNull(message);
        Assert.Contains("v0", message);
        Assert.Contains($"v{ProtocolInfo.ProtocolVersion}", message);
        Assert.Contains("agent package", message);
    }

    [Fact]
    public void Describing_Mismatch_For_Newer_Agent_Should_Point_At_Server_Tool()
        => Assert.Contains(
            "dotnet tool update", ProtocolInfo.DescribeMismatch(ProtocolInfo.ProtocolVersion + 1));

    [Fact]
    public void Reading_Discovery_Json_With_Current_Schema_Should_Return_Dto()
    {
        var json = JsonSerializer.Serialize(Instance(), InspectorJson.Options);

        var read = DiscoveryReader.TryRead(json);

        Assert.NotNull(read);
        Assert.Equal(42, read!.Pid);
        Assert.Equal("avalonia", read.FrameworkId);
    }

    [Fact]
    public void Reading_Discovery_Json_With_Unknown_Schema_Should_Return_Null()
        => Assert.Null(DiscoveryReader.TryRead("""{"schemaVersion":999,"pid":42}"""));

    [Fact]
    public void Reading_Discovery_Json_Without_Schema_Version_Should_Return_Null()
        => Assert.Null(DiscoveryReader.TryRead("""{"pid":42}"""));

    [Fact]
    public void Reading_Malformed_Discovery_Json_Should_Return_Null()
        => Assert.Null(DiscoveryReader.TryRead("{not json"));

    [Fact]
    public void Reading_Discovery_Json_With_String_Schema_Version_Should_Return_Null()
        => Assert.Null(DiscoveryReader.TryRead("""{"schemaVersion":"1","pid":42}"""));

    [Fact]
    public void Reading_Discovery_Json_With_Overflowing_Schema_Version_Should_Return_Null()
        => Assert.Null(DiscoveryReader.TryRead("""{"schemaVersion":99999999999999999999}"""));

    [Fact]
    public void Reading_Incomplete_Current_Schema_Json_Should_Return_Null()
        => Assert.Null(DiscoveryReader.TryRead("""{"schemaVersion":1}"""));

    [Fact]
    public void Deserializing_Capabilities_With_Unknown_Field_Should_Ignore_It()
    {
        // Additive-compat guarantee (amendment A1): unknown fields never break a reader.
        var json = """
            {"product":"XamlMcp.Avalonia","productVersion":"1.0","protocolVersion":1,
             "frameworkId":"avalonia","frameworkVersion":"11.3.18","tools":{},"futureField":true}
            """;

        var capabilities = JsonSerializer.Deserialize<CapabilitiesDto>(json, InspectorJson.Options);

        Assert.NotNull(capabilities);
        Assert.Equal(1, capabilities!.ProtocolVersion);
    }

    [Fact]
    public void Reading_Discovery_Json_With_Unknown_Extra_Fields_Should_Still_Return_Dto()
    {
        // Additive-fields guarantee (amendment A1): unknown JSON members are ignored on read,
        // so additive schema growth never requires a version bump.
        var json = JsonSerializer.Serialize(Instance(), InspectorJson.Options)
            .TrimEnd('}') + ",\"futureField\":\"future\",\"anotherOne\":7}";

        var read = DiscoveryReader.TryRead(json);

        Assert.NotNull(read);
        Assert.Equal(42, read!.Pid);
    }

    [Fact]
    public void Enumerating_A_Missing_Directory_Should_Return_Empty()
        => Assert.Empty(DiscoveryCatalog.Read(
            Path.Combine(Path.GetTempPath(), "xamlmcp-tests", Path.GetRandomFileName())));

    [Fact]
    public void Enumerating_Should_Skip_And_Delete_Unknown_Schema_And_Malformed_Files()
    {
        var directory = Path.Combine(Path.GetTempPath(), "xamlmcp-tests", Path.GetRandomFileName());
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(
                Path.Combine(directory, "good.json"),
                JsonSerializer.Serialize(Instance(), InspectorJson.Options));
            File.WriteAllText(
                Path.Combine(directory, "old-schema.json"),
                JsonSerializer.Serialize(Instance(schemaVersion: 999, pid: 7), InspectorJson.Options));
            File.WriteAllText(Path.Combine(directory, "garbage.json"), "{not json");

            var instances = DiscoveryCatalog.Read(directory);

            Assert.Single(instances);
            Assert.Equal(42, instances[0].Pid);
            Assert.True(File.Exists(Path.Combine(directory, "good.json")));
            Assert.False(File.Exists(Path.Combine(directory, "old-schema.json")));
            Assert.False(File.Exists(Path.Combine(directory, "garbage.json")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
