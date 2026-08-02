using XamlMcp.Agent.Hosting.SourceLocations;
using Xunit;

namespace XamlMcp.Tests.Hosting;

public sealed class SourceLocationFormatterTests
{
    [Fact]
    public void File_Inside_Approved_Root_Should_Be_Relative()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "xamlmcp-source"));
        var file = Path.Combine(root, "Views", "MainView.axaml");

        var result = SourceLocationFormatter.Format(new Uri(file), 12, 9, root);

        Assert.NotNull(result);
        Assert.Equal("Views/MainView.axaml", result.Source);
        Assert.False(result.PathRedacted);
    }

    [Fact]
    public void File_Outside_Approved_Root_Should_Expose_Only_The_Leaf()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "xamlmcp-root"));
        var file = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "private", "MainView.axaml"));

        var result = SourceLocationFormatter.Format(new Uri(file), 4, 2, root);

        Assert.NotNull(result);
        Assert.Equal("MainView.axaml", result.Source);
        Assert.True(result.PathRedacted);
    }

    [Fact]
    public void Missing_Position_Should_Omit_The_Location()
        => Assert.Null(SourceLocationFormatter.Format(new Uri("avares://App/Main.axaml"), 0, 1));
}
