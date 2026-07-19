using System.Text.Json;
using XamlMcp.Server.Android;
using Xunit;

namespace XamlMcp.Tests.Mcp.Android;

public sealed class AndroidAgentDescriptorTests
{
    private const string Token = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

    [Fact]
    public void Parse_Should_Accept_The_Private_App_Descriptor_Contract()
    {
        var started = DateTime.UtcNow.AddSeconds(-2);
        var descriptor = AndroidAgentDescriptor.Parse(JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            devicePort = 43123,
            devicePid = 812,
            processStartMarker = "987654",
            startedUtc = started,
            frameworkId = "maui",
            frameworkVersion = "10.0.80",
            token = Token,
        }));

        Assert.Equal(43123, descriptor.DevicePort);
        Assert.Equal(812, descriptor.DevicePid);
        Assert.Equal("987654", descriptor.ProcessStartMarker);
        Assert.Equal(started, descriptor.StartedUtc);
        Assert.Equal("maui", descriptor.FrameworkId);
        Assert.Equal("10.0.80", descriptor.FrameworkVersion);
        Assert.Equal(Token, descriptor.Token);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"schemaVersion\":2,\"devicePort\":43123,\"devicePid\":1,\"processStartMarker\":\"2\",\"startedUtc\":\"2026-07-19T00:00:00Z\",\"frameworkId\":\"maui\",\"frameworkVersion\":\"10\",\"token\":\"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA\"}")]
    [InlineData("{\"schemaVersion\":1,\"devicePort\":0,\"devicePid\":1,\"processStartMarker\":\"2\",\"startedUtc\":\"2026-07-19T00:00:00Z\",\"frameworkId\":\"maui\",\"frameworkVersion\":\"10\",\"token\":\"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA\"}")]
    [InlineData("{\"schemaVersion\":1,\"devicePort\":43123,\"devicePid\":1,\"processStartMarker\":\"not-numeric\",\"startedUtc\":\"2026-07-19T00:00:00Z\",\"frameworkId\":\"maui\",\"frameworkVersion\":\"10\",\"token\":\"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA\"}")]
    [InlineData("{\"schemaVersion\":1,\"devicePort\":43123,\"devicePid\":1,\"processStartMarker\":\"2\",\"startedUtc\":\"2026-07-19T00:00:00Z\",\"frameworkId\":\"maui\",\"frameworkVersion\":\"10\",\"token\":\"short\"}")]
    public void Parse_Should_Reject_Malformed_Or_Unsafe_Descriptors(string json)
        => Assert.Throws<FormatException>(() => AndroidAgentDescriptor.Parse(json));

    [Fact]
    public void Parse_Should_Reject_Oversized_Input_Without_Echoing_It()
    {
        var secret = new string('S', AndroidAgentDescriptor.MaxJsonCharacters + 1);

        var exception = Assert.Throws<FormatException>(() => AndroidAgentDescriptor.Parse(secret));

        Assert.DoesNotContain(secret, exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Process_Stat_Should_Use_Field_22_After_A_Command_Containing_Spaces_And_Parentheses()
    {
        const string stat = "812 (my app (worker)) S 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 987654 20";

        Assert.Equal("987654", AndroidAgentDescriptor.ParseProcessStartMarker(stat));
        Assert.Throws<FormatException>(() => AndroidAgentDescriptor.ParseProcessStartMarker("bad"));
    }
}
