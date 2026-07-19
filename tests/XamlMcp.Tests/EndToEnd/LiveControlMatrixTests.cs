using System.Text.Json;
using Xunit;
using static XamlMcp.Tests.Mcp.LiveMcpSupport;

namespace XamlMcp.Tests.EndToEnd;

/// <summary>
/// M12: the (control × interaction) matrix, driven through the full production stack
/// (McpClient → stdio server → pipe → agent) against SampleApp's control pages. Cells either
/// pass or pin a documented typed gap (see docs/specs/2026-07-19-control-matrix-findings.md) —
/// a silent no-op is always a failure.
/// </summary>
[Collection("sample-app-matrix")]
public class LiveControlMatrixTests(SampleAppFixture fixture)
{
    private readonly SampleAppFixture _fx = fixture;

    [Fact]
    public async Task Selecting_A_TabItem_Should_Switch_The_Visible_Page()
    {
        await SelectTab("selectionTab");
        Assert.Equal("True", await Prop("selectionTab", "IsSelected"));

        await SelectTab("basicsTab");
        Assert.Equal("True", await Prop("basicsTab", "IsSelected"));
        Assert.Equal("False", await Prop("selectionTab", "IsSelected"));
    }

    // ---- shared drive helpers (consumed by every family below) ----

    private async Task<(long Snap, int Node)> Find(string name)
    {
        var tree = JsonDocument.Parse(await CallText(_fx.Client, "tree")).RootElement;
        return (tree.GetProperty("snapshotId").GetInt64(), RequireNodeId(tree, name));
    }

    private async Task<string> Prop(string name, string property)
    {
        var (snap, node) = await Find(name);
        var props = JsonDocument.Parse(await CallText(_fx.Client, "props",
            new() { ["snapshotId"] = snap, ["nodeId"] = node, ["filter"] = property })).RootElement;
        foreach (var row in props.GetProperty("properties").EnumerateArray())
        {
            if (row.GetProperty("name").GetString() == property)
            {
                return row.GetProperty("value").TryGetProperty("text", out var t)
                    ? t.GetString() ?? ""
                    : "";
            }
        }

        return "<missing>";
    }

    private async Task Action(string name, string pattern, string? args = null)
    {
        var (snap, node) = await Find(name);
        var call = new Dictionary<string, object?>
        {
            ["snapshotId"] = snap,
            ["nodeId"] = node,
            ["pattern"] = pattern,
            ["settleMs"] = 0,
        };
        if (args is not null)
        {
            call["args"] = args;
        }

        await CallText(_fx.Client, "action", call);
    }

    private Task Click(string name) => Input(name, "click");

    private async Task Input(string name, string kind, string? text = null)
    {
        var (snap, node) = await Find(name);
        var call = new Dictionary<string, object?>
        {
            ["snapshotId"] = snap,
            ["nodeId"] = node,
            ["kind"] = kind,
            ["settleMs"] = 0,
        };
        if (text is not null)
        {
            call["text"] = text;
        }

        await CallText(_fx.Client, "input", call);
    }

    private Task SelectTab(string tabName) => Action(tabName, "select");
}
