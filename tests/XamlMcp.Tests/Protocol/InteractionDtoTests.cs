using System.Text.Json;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Tests.Protocol;

public class InteractionDtoTests
{
    private static T RoundTrip<T>(T value)
        => JsonSerializer.Deserialize<T>(
            JsonSerializer.Serialize(value, InspectorJson.Options), InspectorJson.Options)!;

    [Fact]
    public void Deserializing_A_Minimal_Click_Should_Apply_Defaults()
    {
        var request = JsonSerializer.Deserialize<InputRequest>(
            """{"kind":"click","x":10,"y":20}""", InspectorJson.Options)!;
        Assert.Equal("click", request.Kind);
        Assert.Equal("left", request.Button);
        Assert.Equal(1, request.ClickCount);
        Assert.Equal("routed", request.Mechanism);
        Assert.Null(request.Ref);
    }

    [Fact]
    public void RoundTripping_An_ActionRequest_Should_Preserve_Slot_Selection()
    {
        var request = new ActionRequest
        {
            Ref = new NodeRef(3, 7), Pattern = "command",
            CommandOwner = "Button", CommandProperty = "Command",
        };
        var back = RoundTrip(request);
        Assert.Equal("command", back.Pattern);
        Assert.Equal("Button", back.CommandOwner);
    }

    [Fact]
    public void RoundTripping_An_OpenAssetResult_Should_Preserve_Bytes_As_Base64()
    {
        var result = new OpenAssetResult("avares://TestHost/Assets/sample.txt",
            "text/plain", 4, new byte[] { 1, 2, 3, 4 });
        var json = JsonSerializer.Serialize(result, InspectorJson.Options);
        Assert.Contains("\"data\":\"AQIDBA==\"", json);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, RoundTrip(result).Data);
    }

    [Fact]
    public void Serializing_A_PropsResult_Should_Emit_Patterns_And_CommandSlots()
    {
        var result = new PropsResult([], ["invoke"],
            [new CommandSlotDto("Button", "Command", "CommandParameter", true)]);
        var json = JsonSerializer.Serialize(result, InspectorJson.Options);
        Assert.Contains("\"patterns\":[\"invoke\"]", json);
        Assert.Contains("\"commandProperty\":\"Command\"", json);
    }
}
