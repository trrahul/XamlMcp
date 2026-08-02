using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Tests.Hosting;

public sealed class SemanticTreeCompactorTests
{
    [Fact]
    public void Compact_Should_Elide_Layout_Intermediates_And_Keep_Semantic_Descendants()
    {
        var button = new TreeNodeDto(3, "Button", "save", 0, null, null);
        var layout = new TreeNodeDto(2, "Border", null, 1, null, [button]);
        var root = new TreeNodeDto(1, "Window", null, 1, null, [layout]);
        var raw = new TreeResult(7, [root], false, 3);

        var compact = SemanticTreeCompactor.Compact(raw);

        Assert.Equal("semantic", compact.Profile);
        Assert.Equal(1, compact.OmittedNodes);
        Assert.Equal("save", Assert.Single(Assert.Single(compact.Roots).Children!).Name);
        Assert.Equal(1, compact.Roots[0].OmittedDescendants);
    }

    [Fact]
    public void Compact_Should_Keep_Text_And_Automation_Id_Nodes()
    {
        var text = new TreeNodeDto(
            2, "TextBlock", null, 0, new Dictionary<string, string> { ["text"] = "Ready" }, null);
        var automated = new TreeNodeDto(
            3, "Border", null, 0, new Dictionary<string, string> { ["automationId"] = "status" }, null);
        var raw = new TreeResult(1, [new TreeNodeDto(1, "Window", null, 2, null, [text, automated])], false, 3);

        var compact = SemanticTreeCompactor.Compact(raw);

        Assert.Equal(3, compact.TotalNodes);
        Assert.Equal(0, compact.OmittedNodes);
    }
}
