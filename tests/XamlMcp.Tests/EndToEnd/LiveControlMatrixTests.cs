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

    // ---- Selection family (T3): ComboBox + multi-select ListBox ----

    [Fact]
    public async Task Expanding_The_ComboBox_Should_Open_The_Dropdown_Popup()
    {
        await SelectTab("selectionTab");

        await Action("fruitCombo", "expand");
        Assert.Equal("True", await Prop("fruitCombo", "IsDropDownOpen"));

        // Fresh search - the popup's ComboBoxItems only exist in the tree while open.
        var search = JsonDocument.Parse(await CallText(_fx.Client, "search",
            new() { ["type"] = "ComboBoxItem", ["text"] = "Banana" })).RootElement;
        Assert.True(search.GetProperty("totalMatches").GetInt32() > 0);

        await Action("fruitCombo", "collapse");
        Assert.Equal("False", await Prop("fruitCombo", "IsDropDownOpen"));
    }

    [Fact]
    public async Task Selecting_A_ComboBoxItem_Should_Update_SelectedIndex()
    {
        await SelectTab("selectionTab");

        await Action("fruitCombo", "expand");

        // Items are unnamed, so the Action(name) helper can't resolve them - search then
        // dispatch directly against the search's own snapshot/node (Find() would mint a fresh
        // tree snapshot and invalidate the search's ids before they're used).
        var (snap, node) = await SearchExact("ComboBoxItem", "Banana");
        await ActionAt(snap, node, "select");

        Assert.Equal("1", await Prop("fruitCombo", "SelectedIndex"));

        if (await Prop("fruitCombo", "IsDropDownOpen") == "True")
        {
            await Action("fruitCombo", "collapse");
        }
    }

    [Fact]
    public async Task Collapsing_The_ComboBox_Should_Close_The_Dropdown_Popup()
    {
        await SelectTab("selectionTab");

        await Action("fruitCombo", "expand");
        await Action("fruitCombo", "collapse");

        Assert.Equal("False", await Prop("fruitCombo", "IsDropDownOpen"));
    }

    [Fact]
    public async Task MultiSelect_ListBox_Should_Support_Select_AddToSelection_And_RemoveFromSelection()
    {
        await SelectTab("selectionTab");

        var (redSnap, redNode) = await SearchExact("ListBoxItem", "Red");
        await ActionAt(redSnap, redNode, "select");

        var (blueSnap, blueNode) = await SearchExact("ListBoxItem", "Blue");
        await ActionAt(blueSnap, blueNode, "addToSelection");

        Assert.Equal("True", await SearchItemProp("ListBoxItem", "Red", "IsSelected"));
        Assert.Equal("True", await SearchItemProp("ListBoxItem", "Blue", "IsSelected"));

        var (redSnap2, redNode2) = await SearchExact("ListBoxItem", "Red");
        await ActionAt(redSnap2, redNode2, "removeFromSelection");

        Assert.Equal("False", await SearchItemProp("ListBoxItem", "Red", "IsSelected"));
        Assert.Equal("True", await SearchItemProp("ListBoxItem", "Blue", "IsSelected"));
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

    // ---- item-scoped helpers (unnamed nodes reached only via search) ----

    /// <summary>Fresh search by type+text; returns the exact-text match's own (snapshotId, nodeId).</summary>
    private async Task<(long Snap, int Node)> SearchExact(string type, string text)
    {
        var result = JsonDocument.Parse(await CallText(_fx.Client, "search",
            new() { ["type"] = type, ["text"] = text })).RootElement;
        var snap = result.GetProperty("snapshotId").GetInt64();
        foreach (var match in result.GetProperty("matches").EnumerateArray())
        {
            if (match.TryGetProperty("keyProps", out var keyProps) &&
                keyProps.TryGetProperty("text", out var t) &&
                t.GetString() == text)
            {
                return (snap, match.GetProperty("nodeId").GetInt32());
            }
        }

        throw new InvalidOperationException($"No {type} with exact text '{text}' found in search results.");
    }

    private async Task ActionAt(long snap, int node, string pattern, string? args = null)
    {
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

    private async Task<string> PropAt(long snap, int node, string property)
    {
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

    /// <summary>Re-searches by exact type+text (ids from an earlier search/tree are stale by now) and reads one property.</summary>
    private async Task<string> SearchItemProp(string type, string text, string property)
    {
        var (snap, node) = await SearchExact(type, text);
        return await PropAt(snap, node, property);
    }
}
