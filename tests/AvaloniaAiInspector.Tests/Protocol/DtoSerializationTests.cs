using System.Text.Json;
using AvaloniaAiInspector.Protocol;
using Xunit;

namespace AvaloniaAiInspector.Tests.Protocol;

public class DtoSerializationTests
{
    [Fact]
    public void ValueDto_Should_Serialize_Kind_As_CamelCase_String()
    {
        var dto = new ValueDto(ValueKind.ControlRef, "Button#loginButton", "Avalonia.Controls.Button", null, false);
        var json = JsonSerializer.Serialize(dto, InspectorJson.Options);
        Assert.Contains("\"kind\":\"controlRef\"", json);
        Assert.Contains("\"text\":\"Button#loginButton\"", json);
    }

    [Fact]
    public void ValueDto_Should_Omit_Null_Members()
    {
        var dto = new ValueDto(ValueKind.Null, null, null, null, false);
        var json = JsonSerializer.Serialize(dto, InspectorJson.Options);
        Assert.DoesNotContain("typeName", json);
        Assert.DoesNotContain("summary", json);
    }

    [Fact]
    public void NodeRef_Should_Round_Trip()
    {
        var original = new NodeRef(3, 42);
        var json = JsonSerializer.Serialize(original, InspectorJson.Options);
        var back = JsonSerializer.Deserialize<NodeRef>(json, InspectorJson.Options);
        Assert.Equal(original, back);
    }

    [Fact]
    public void TreeResult_Should_Round_Trip_With_Nested_Children()
    {
        var child = new TreeNodeDto(2, "TextBlock", null, 0, null, null);
        var root = new TreeNodeDto(1, "Window", "MainWindow",
            1, new Dictionary<string, string> { ["Title"] = "App" }, new[] { child });
        var original = new TreeResult(7, new[] { root }, Truncated: false, TotalNodes: 2);

        var json = JsonSerializer.Serialize(original, InspectorJson.Options);
        var back = JsonSerializer.Deserialize<TreeResult>(json, InspectorJson.Options)!;

        Assert.Equal(7, back.SnapshotId);
        Assert.Equal("MainWindow", back.Roots[0].Name);
        Assert.Equal("TextBlock", back.Roots[0].Children![0].Type);
        Assert.Equal("App", back.Roots[0].KeyProps!["Title"]);
        Assert.False(back.Truncated);
        Assert.Equal(2, back.TotalNodes);
    }

    [Fact]
    public void Every_Error_Code_Should_Have_A_Kebab_Case_Name()
    {
        foreach (var code in Enum.GetValues<InspectorErrorCode>())
        {
            var name = InspectorErrorCodeNames.Name(code);
            Assert.Matches("^[a-z]+(-[a-z]+)*$", name);
        }
    }
}
