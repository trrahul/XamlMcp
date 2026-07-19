using System.Text.Json;
using ModelContextProtocol.Protocol;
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

    // ---- Toggle, range and text families (T4): treeTab / textTab / basicsTab ----

    // Discover-and-pin: TreeViewItemAutomationPeer (Avalonia 11.3.18) only implements
    // IScrollProvider (inherited from ItemsControlAutomationPeer) - it advertises neither
    // IExpandCollapseProvider nor ISelectionItemProvider, so action expand/select are a typed
    // cannot-execute, confirmed live before writing this test (see
    // docs/specs/2026-07-19-control-matrix-findings.md). IsExpanded/IsSelected are still plain
    // AvaloniaProperties, so set-prop is the working path.
    [Fact]
    public async Task Expanding_A_TreeViewItem_Via_Action_Is_A_Documented_Gap_And_SetProp_IsExpanded_Works()
    {
        await SelectTab("treeTab");

        var (expandIsError, expandText) = await TryAction("docsNode", "expand");
        Assert.True(expandIsError);
        Assert.Contains("cannot-execute", expandText, StringComparison.Ordinal);
        Assert.Contains("unsupported on TreeViewItem", expandText, StringComparison.Ordinal);

        await SetProp("docsNode", "IsExpanded", "true");
        Assert.Equal("True", await Prop("docsNode", "IsExpanded"));

        // reportsNode is a nested TreeViewItem that only realizes in the visual tree once
        // docsNode is expanded - Find() re-searches, so it becomes reachable here. Expanding both
        // levels at once is exactly the scenario that motivated Find()'s search-based rewrite
        // above (see its doc comment) - Avalonia never un-mounts the realized containers even
        // after the collapse below, so every later cell in this file depends on Find() staying
        // immune to that permanently deepened tree.
        await SetProp("reportsNode", "IsExpanded", "true");
        Assert.Equal("True", await Prop("reportsNode", "IsExpanded"));

        await SetProp("docsNode", "IsExpanded", "false");
        Assert.Equal("False", await Prop("docsNode", "IsExpanded"));
    }

    // Discover-and-pin: same peer gap as above - select is cannot-execute on TreeViewItem;
    // IsSelected (owner SelectingItemsControl) round-trips via set-prop.
    [Fact]
    public async Task Selecting_A_TreeViewItem_Via_Action_Is_A_Documented_Gap_And_SetProp_IsSelected_Works()
    {
        await SelectTab("treeTab");

        var (selectIsError, selectText) = await TryAction("picturesNode", "select");
        Assert.True(selectIsError);
        Assert.Contains("cannot-execute", selectText, StringComparison.Ordinal);
        Assert.Contains("unsupported on TreeViewItem", selectText, StringComparison.Ordinal);

        await SetProp("picturesNode", "IsSelected", "true");
        Assert.Equal("True", await Prop("picturesNode", "IsSelected"));
    }

    [Fact]
    public async Task Expanding_The_Expander_Should_Set_IsExpanded_And_Collapsing_Should_Clear_It()
    {
        await SelectTab("treeTab");

        // Unlike TreeViewItem, ExpanderAutomationPeer does implement IExpandCollapseProvider -
        // confirmed live; no gap here.
        await Action("detailsExpander", "expand");
        Assert.Equal("True", await Prop("detailsExpander", "IsExpanded"));

        await Action("detailsExpander", "collapse");
        Assert.Equal("False", await Prop("detailsExpander", "IsExpanded"));
    }

    [Fact]
    public async Task Toggling_The_ToggleSwitch_Should_Flip_IsChecked_False_True_False()
    {
        await SelectTab("treeTab");

        Assert.Equal("False", await Prop("darkSwitch", "IsChecked"));

        await Action("darkSwitch", "toggle");
        Assert.Equal("True", await Prop("darkSwitch", "IsChecked"));

        await Action("darkSwitch", "toggle");
        Assert.Equal("False", await Prop("darkSwitch", "IsChecked"));
    }

    // RadioButtonAutomationPeer implements ISelectionItemProvider directly (confirmed live) -
    // select works as the first-choice pattern, no toggle fallback needed.
    [Fact]
    public async Task Selecting_A_RadioButton_Should_Check_It_And_Uncheck_Its_Group_Peer()
    {
        await SelectTab("treeTab");

        await Action("sizeLarge", "select");

        Assert.Equal("True", await Prop("sizeLarge", "IsChecked"));
        Assert.Equal("False", await Prop("sizeSmall", "IsChecked"));
    }

    // Three toggles cycle IsChecked False -> True -> null (indeterminate) -> False (ToggleButton's
    // own Toggle() logic, confirmed live). The indeterminate bool? null value has no wire "text"
    // (ValueCodec.Encode(null) is ValueKind.Null with Text omitted - the null-omitting profile),
    // so Prop's TryGetProperty("text") returns false and the helper reports "".
    [Fact]
    public async Task Toggling_The_TriState_CheckBox_Three_Times_Should_Cycle_False_True_Indeterminate_False()
    {
        await SelectTab("treeTab");

        Assert.Equal("False", await Prop("triCheck", "IsChecked"));

        await Action("triCheck", "toggle");
        Assert.Equal("True", await Prop("triCheck", "IsChecked"));

        await Action("triCheck", "toggle");
        Assert.Equal("", await Prop("triCheck", "IsChecked"));

        await Action("triCheck", "toggle");
        Assert.Equal("False", await Prop("triCheck", "IsChecked"));
    }

    [Fact]
    public async Task Setting_The_Slider_RangeValue_Should_Update_Value()
    {
        await SelectTab("basicsTab");
        try
        {
            await Action("volumeSlider", "rangeValue", "60");
            Assert.Equal("60", await Prop("volumeSlider", "Value"));
        }
        finally
        {
            await Action("volumeSlider", "rangeValue", "25");
        }
    }

    // Discover-and-pin: NumericUpDown has no dedicated automation peer (falls back to the
    // provider-less base ControlAutomationPeer), so rangeValue is a typed cannot-execute -
    // confirmed live. Value (decimal?, owner NumericUpDown, unambiguous) round-trips via set-prop.
    [Fact]
    public async Task Setting_NumericUpDown_RangeValue_Via_Action_Is_A_Documented_Gap_And_SetProp_Value_Works()
    {
        await SelectTab("textTab");

        var (rangeIsError, rangeText) = await TryAction("quantityBox", "rangeValue", "5");
        Assert.True(rangeIsError);
        Assert.Contains("cannot-execute", rangeText, StringComparison.Ordinal);
        Assert.Contains("unsupported on NumericUpDown", rangeText, StringComparison.Ordinal);

        await SetProp("quantityBox", "Value", "5");
        Assert.Equal("5", await Prop("quantityBox", "Value"));
    }

    [Fact]
    public async Task Typing_Into_The_MultiLine_TextBox_Should_Update_Text_And_SetProp_Should_RoundTrip()
    {
        await SelectTab("textTab");

        await Click("notesBox");
        await Input("notesBox", "type", "line1");
        Assert.Contains("line1", await Prop("notesBox", "Text"), StringComparison.Ordinal);

        // owner: TextBlock - TextBox.Text is an AddOwner of TextBlock's property, and TextSearch's
        // attached Text is also registered, making the bare name ambiguous (same as
        // LiveSampleAppTests' set-prop call).
        await SetProp("notesBox", "Text", "reset", owner: "TextBlock");
        Assert.Equal("reset", await Prop("notesBox", "Text"));
    }

    // Password-box discipline: set-prop's write functionally round-trips (asserted below), but
    // props' read-back of Text on a PasswordChar box returns the value in CLEAR TEXT - confirmed
    // live (search's keyProps.text and props' TextBlock.Text row both showed "s3cret" unmasked).
    // This assertion intentionally checks only the functional round-trip, not the disclosure - see
    // docs/specs/2026-07-19-control-matrix-findings.md for the masked-read finding flagged for the
    // T8 gate; do not read the pass below as blessing the clear-text exposure.
    [Fact]
    public async Task Setting_The_PasswordBox_Text_Should_RoundTrip_Functionally()
    {
        await SelectTab("textTab");

        await SetProp("secretBox", "Text", "s3cret", owner: "TextBlock");
        Assert.Equal("s3cret", await Prop("secretBox", "Text"));
    }

    // ---- shared drive helpers (consumed by every family below) ----

    // T4 discovered gap (recorded in docs/specs/2026-07-19-control-matrix-findings.md): once a
    // TreeViewItem branch is expanded two levels deep (docsNode, then its nested reportsNode),
    // Avalonia's non-virtualizing item realization is permanent - collapsing again does not
    // un-mount the materialized containers. A bare `tree` call (unlimited depth, a recursive
    // "Children" DTO) then reproducibly throws a server-side JsonException ("possible object
    // cycle... or depth larger than 64") for the REST of this fixture's lifetime, since the whole
    // matrix suite shares one live SampleApp/TreeView instance (ICollectionFixture). `search`
    // returns a flat match list with no recursive nesting, so it is immune regardless of how deep
    // the real visual tree gets - Find() therefore resolves named nodes via `search` (name=exact),
    // not `tree`, so every cell in this file (not just the TreeViewItem ones) stays safe once T4's
    // nested-expand cell has run.
    private async Task<(long Snap, int Node)> Find(string name)
    {
        var result = JsonDocument.Parse(await CallText(_fx.Client, "search",
            new() { ["name"] = name })).RootElement;
        var snap = result.GetProperty("snapshotId").GetInt64();
        foreach (var match in result.GetProperty("matches").EnumerateArray())
        {
            return (snap, match.GetProperty("nodeId").GetInt32());
        }

        throw new InvalidOperationException($"'{name}' not found via search.");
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

    /// <summary>Writes one property via set-prop; owner disambiguates when the bare name is ambiguous.</summary>
    private async Task SetProp(string name, string property, string value, string? owner = null)
    {
        var (snap, node) = await Find(name);
        var call = new Dictionary<string, object?>
        {
            ["snapshotId"] = snap,
            ["nodeId"] = node,
            ["name"] = property,
            ["value"] = value,
            ["settleMs"] = 0,
        };
        if (owner is not null)
        {
            call["owner"] = owner;
        }

        await CallText(_fx.Client, "set-prop", call);
    }

    /// <summary>Calls action directly (bypassing CallText's success assertion) to pin a documented typed-error gap.</summary>
    private async Task<(bool IsError, string Text)> TryAction(string name, string pattern, string? args = null)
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

        var result = await _fx.Client.CallToolAsync("action", call);
        var text = result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text ?? "";
        return (result.IsError == true, text);
    }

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
