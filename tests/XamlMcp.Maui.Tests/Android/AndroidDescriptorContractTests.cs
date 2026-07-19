using System.Text;
using System.Text.Json;
using XamlMcp.Maui.Platforms.Android;
using Xunit;

namespace XamlMcp.Maui.Tests.Android;

public sealed class AndroidDescriptorContractTests
{
    [Fact]
    public void Create_Should_Use_A_Fresh_256_Bit_Base64Url_Token_And_Required_Fields()
    {
        var first = AndroidAgentDescriptor.Create(
            devicePort: 43210,
            devicePid: 123,
            processStartMarker: "987654",
            frameworkId: "maui",
            frameworkVersion: "10.0.80");
        var second = AndroidAgentDescriptor.Create(43210, 123, "987654", "maui", "10.0.80");

        Assert.Equal(AndroidAgentDescriptor.CurrentSchemaVersion, first.SchemaVersion);
        Assert.Equal(43210, first.DevicePort);
        Assert.Equal(123, first.DevicePid);
        Assert.Equal("987654", first.ProcessStartMarker);
        Assert.InRange(first.StartedUtc, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow);
        Assert.Equal("maui", first.FrameworkId);
        Assert.Equal("10.0.80", first.FrameworkVersion);
        Assert.Equal(43, first.Token.Length);
        Assert.All(first.Token, character => Assert.True(
            char.IsAsciiLetterOrDigit(character) || character is '-' or '_'));
        Assert.Equal(32, DecodeBase64Url(first.Token).Length);
        Assert.NotEqual(first.Token, second.Token);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65536)]
    public void Create_Should_Reject_Invalid_Ports(int port)
        => Assert.Throws<ArgumentOutOfRangeException>(() =>
            AndroidAgentDescriptor.Create(port, 123, "1", "maui", "10"));

    [Fact]
    public void Proc_Start_Parser_Should_Handle_Spaces_And_Parentheses_In_Process_Name()
    {
        const string stat = "123 (name with ) paren) S 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 987654 20";

        Assert.Equal("987654", AndroidAgentDescriptor.ParseProcessStartMarker(stat));
        Assert.Throws<FormatException>(() => AndroidAgentDescriptor.ParseProcessStartMarker("bad"));
    }

    [Fact]
    public void Store_Should_Atomically_Replace_And_Remove_The_Private_Descriptor()
    {
        var privateDirectory = Directory.CreateTempSubdirectory("xamlmcp-android-private-");
        try
        {
            using var store = new AndroidDescriptorStore(privateDirectory.FullName);
            var first = AndroidAgentDescriptor.Create(41001, 101, "start-1", "maui", "10.0.80");
            store.Write(first);

            Assert.Equal(
                Path.Combine(privateDirectory.FullName, "xamlmcp", "android-agent.json"),
                store.DescriptorPath);
            Assert.True(File.Exists(store.DescriptorPath));
            Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(store.DescriptorPath)!, "*.tmp"));
            var firstJson = JsonDocument.Parse(File.ReadAllBytes(store.DescriptorPath)).RootElement;
            Assert.Equal(first.Token, firstJson.GetProperty("token").GetString());

            var second = AndroidAgentDescriptor.Create(41002, 102, "start-2", "maui", "10.0.80");
            store.Write(second);
            var bytes = File.ReadAllBytes(store.DescriptorPath);
            Assert.DoesNotContain(first.Token, Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
            Assert.Equal(second.Token, JsonDocument.Parse(bytes).RootElement
                .GetProperty("token").GetString());

            store.Delete();
            store.Delete();
            Assert.False(File.Exists(store.DescriptorPath));
        }
        finally { privateDirectory.Delete(recursive: true); }
    }

    private static byte[] DecodeBase64Url(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - padded.Length % 4) % 4);
        return Convert.FromBase64String(padded);
    }
}
