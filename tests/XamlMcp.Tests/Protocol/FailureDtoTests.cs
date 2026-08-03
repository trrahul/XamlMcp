using System.Text.Json;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Tests.Protocol;

public sealed class FailureDtoTests
{
    [Fact]
    public void Failure_Contract_Should_Round_Trip_An_Opaque_Cursor_And_Bounded_Entry()
    {
        var original = new FailuresResult(
            new FailureCursorDto("attachment-a", 7),
            [new FailureEntryDto(7, DateTimeOffset.UnixEpoch, "binding", "path-error",
                "Could not resolve Name.", "TextBlock")],
            Total: 1,
            Truncated: false);

        var json = JsonSerializer.Serialize(original, InspectorJson.Options);
        var actual = JsonSerializer.Deserialize<FailuresResult>(json, InspectorJson.Options);

        Assert.NotNull(actual);
        Assert.Equal("attachment-a", actual.NextCursor.Scope);
        Assert.Equal(7, actual.NextCursor.Version);
        var entry = Assert.Single(actual.Entries);
        Assert.Equal("binding", entry.Kind);
        Assert.Equal("path-error", entry.Category);
        Assert.Equal("TextBlock", entry.SourceType);
    }

    [Fact]
    public void Failure_Rules_Should_Define_Fixed_Retention_Query_And_Text_Bounds()
    {
        Assert.Equal(512, FailureRules.RetainedEntries);
        Assert.Equal(50, FailureRules.DefaultMaxEntries);
        Assert.Equal(100, FailureRules.MaximumMaxEntries);
        Assert.Equal(512, FailureRules.MaximumMessageLength);
    }
}
