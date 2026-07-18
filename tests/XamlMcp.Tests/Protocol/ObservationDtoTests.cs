using System.Text.Json;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Tests.Protocol;

public class ObservationDtoTests
{
    [Fact]
    public void Deserializing_Omitted_Observe_Should_Be_Null_And_Defaults_Should_Apply()
    {
        var request = JsonSerializer.Deserialize<SetPropRequest>(
            """{"name":"Width"}""", InspectorJson.Options)!;
        Assert.Null(request.Observe);

        var options = JsonSerializer.Deserialize<ObserveOptionsDto>("{}", InspectorJson.Options)!;
        Assert.True(options.Enabled);
        Assert.Equal(250, options.SettleMs);
        Assert.Equal("none", options.Snapshot);
        Assert.False(options.PixelHash);
    }

    [Fact]
    public void Serializing_A_Result_Without_Digest_Should_Omit_The_Fields()
    {
        var json = JsonSerializer.Serialize(
            new PseudoClassResult(["a"]), InspectorJson.Options);
        Assert.DoesNotContain("digest", json);
        Assert.DoesNotContain("snapshot", json);
    }

    [Fact]
    public void RoundTripping_A_Digest_Should_Preserve_Categories_And_Totals()
    {
        var digest = new ChangeDigestDto(
            [new DigestNodeDto("/Window/StackPanel[0]/Button#go", "Button", "go")], 5,
            [], 0,
            [new DigestPropertyChangeDto(
                new DigestNodeDto("/Window", "Window", null), "isVisible", "true", "false")], 1,
            [new DigestTopLevelChangeDto("popup-opened", "PopupRoot", null)], 1,
            null, 250, "attribution note");
        var back = JsonSerializer.Deserialize<ChangeDigestDto>(
            JsonSerializer.Serialize(digest, InspectorJson.Options), InspectorJson.Options)!;
        Assert.Equal(5, back.NodesAddedTotal);
        Assert.Equal("isVisible", back.PropertyChanges[0].Property);
        Assert.Equal("popup-opened", back.TopLevelChanges[0].Kind);
    }
}
