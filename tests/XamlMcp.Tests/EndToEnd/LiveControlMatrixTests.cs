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

    // Pins the T4-discovered infra gap (findings ledger tree-depth row; roadmap tracks the
    // product fix): a two-level TreeView expansion permanently deepens the visual tree past
    // System.Text.Json's default MaxDepth (64), and a bare `tree` call then fails SERVER-side.
    // Today that failure is an UNTYPED -32603 internal error - this cell pins that exact wire
    // shape so the planned depth cap (or any regression toward a hang/session kill) fails
    // loudly, and proves the session survives the error. Self-contained: it deepens the tree
    // itself, so it holds regardless of cell order; every other cell is immune via the
    // search-based Find().
    [Fact]
    public async Task Bare_Tree_On_A_Deepened_Visual_Tree_Should_Fail_Untyped_But_Leave_The_Session_Alive()
    {
        await SelectTab("treeTab");
        await SetProp("docsNode", "IsExpanded", "true");
        await SetProp("reportsNode", "IsExpanded", "true");

        var result = await _fx.Client.CallToolAsync("tree", new Dictionary<string, object?>());
        var text = result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text ?? "";
        Assert.True(result.IsError == true, $"bare tree unexpectedly succeeded: {text}");
        Assert.Contains("depth", text, StringComparison.OrdinalIgnoreCase);

        // The session survives the serialization failure: reads still answer.
        Assert.Equal("True", await Prop("docsNode", "IsExpanded"));
        await SetProp("docsNode", "IsExpanded", "false");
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

    // ---- Popup-hosted family (T5): menus, context menu, pickers, autocomplete ----

    [Fact]
    public async Task The_Menu_Bar_Should_Support_Open_Invoke_Disabled_And_Gap_Semantics()
    {
        // One deterministic choreography: menu open/close is stateful in the shared app, so the
        // three menu cells run as ordered phases of a single open→act→close cycle each.
        // T7 pinned MenuItemAutomationPeer as provider-less on both lines, so menus are driven
        // with routed clicks, not action invoke. Open/close go through the state-checked helpers:
        // DefaultMenuInteractionHandler.PointerPressed TOGGLES a top-level item, and a window-level
        // Escape only reaches the handler when keyboard focus sits inside the menu — which routed
        // synthesized clicks do not guarantee. Blind Click/Escape choreography is therefore
        // order-dependent; check-then-act is not.
        await EnsureMenuClosed("menuFile");

        // Phase 1: open the File menu, invoke a leaf item with a routed click (the popup items
        // are safely clickable right after opening because `input` flushes the composited scene
        // before hit-testing; the invoke closes the menu).
        await OpenMenu("menuFile");
        await Click("menuFileNew");
        Assert.Equal("menu:new", await Prop("menuStatus", "Text"));

        // Phase 2: a disabled item ignores invocation (its Click handler never fires).
        await SetProp("menuStatus", "Text", "(reset)", owner: "TextBlock");
        await OpenMenu("menuFile");
        var (exitError, _) = await TryAction("menuFileExit", "invoke");
        Assert.Equal("(reset)", await Prop("menuStatus", "Text"));
        Assert.True(exitError); // provider-less + disabled: a typed gap either way

        // Phase 3: action invoke on a MenuItem is a documented typed gap (submenu items exist
        // in the tree only while the popup is open). The menu is still open from Phase 2 -
        // a failed action call does not close it - but OpenMenu is a no-op when already open.
        await OpenMenu("menuFile");
        var (isError, text) = await TryAction("menuFileNew", "invoke");
        await EnsureMenuClosed("menuFile");
        Assert.True(isError);
        Assert.Contains("cannot-execute", text);
    }

    [Fact]
    public async Task Right_Clicking_The_Context_Target_Should_Open_Its_Context_Menu()
    {
        await SelectTab("pickersTab");

        // The right-click can immediately follow the settleMs:0 tab switch because `input`
        // flushes the composited scene before hit-testing (the M12 stale-scene fix).
        var (snap, node) = await Find("contextTarget");
        await CallText(_fx.Client, "input", new()
        {
            ["snapshotId"] = snap,
            ["nodeId"] = node,
            ["kind"] = "click",
            ["button"] = "right",
            ["settleMs"] = 100,
        });

        var search = JsonDocument.Parse(await CallText(_fx.Client, "search",
            new() { ["name"] = "contextCopy" })).RootElement;
        Assert.True(search.GetProperty("totalMatches").GetInt32() > 0);

        await Click("contextCopy");
        Assert.Equal("menu:copy", await Prop("menuStatus", "Text"));
    }

    [Fact]
    public async Task Typing_Into_The_AutoCompleteBox_Should_Open_Suggestions_For_Selection()
    {
        await SelectTab("textTab");

        // The suggestion logic listens on the template's inner TextBox - routed text raised on
        // the AutoCompleteBox node itself never reaches it (bubbling goes up, not down).
        var (snap, node) = await FindDescendantOf("searchBox", "TextBox");
        await CallText(_fx.Client, "input", new()
        {
            ["snapshotId"] = snap,
            ["nodeId"] = node,
            ["kind"] = "click",
            ["settleMs"] = 0,
        });
        (snap, node) = await FindDescendantOf("searchBox", "TextBox");
        await CallText(_fx.Client, "input", new()
        {
            ["snapshotId"] = snap,
            ["nodeId"] = node,
            ["kind"] = "type",
            ["text"] = "Au",
            ["settleMs"] = 100,
        });

        Assert.Equal("True", await Prop("searchBox", "IsDropDownOpen"));

        var (itemSnap, itemNode) = await SearchExact("ListBoxItem", "Austria");
        await ActionAt(itemSnap, itemNode, "select");
        Assert.Equal("Austria", await Prop("searchBox", "Text"));

        // Deterministic cleanup: a window-level Escape never reaches the popup (bubbling goes
        // up and popups are separate TopLevels), so close via the property and prove it took.
        await SetProp("searchBox", "IsDropDownOpen", "false");
        Assert.Equal("False", await Prop("searchBox", "IsDropDownOpen"));
    }

    [Fact]
    public async Task Action_Expand_On_The_DatePicker_Should_Be_A_Typed_Gap()
    {
        await SelectTab("pickersTab");

        // T7: DatePicker/TimePicker peers expose only the value pattern on both lines.
        var (dateIsError, dateText) = await TryAction("datePicker", "expand");
        Assert.True(dateIsError);
        Assert.Contains("cannot-execute", dateText);

        var (timeIsError, timeText) = await TryAction("timePicker", "expand");
        Assert.True(timeIsError);
        Assert.Contains("cannot-execute", timeText);
    }

    // ---- Scroll + virtualization family (T6): scrollTab ----

    // ScrollViewerAutomationPeer.SetScrollPercent writes Owner.Offset directly (confirmed in
    // _reference/Avalonia-11/.../ScrollViewerAutomationPeer.cs) - the wire shape is percent-based
    // (0..100 on the scrollVertical/scrollHorizontal action args), not a pixel/line delta as the
    // plan speculated. scrollTail sits in a plain (non-virtualizing) StackPanel, so it stays in
    // the visual tree at every offset - visual-tree membership is not the same thing as viewport
    // visibility.
    [Fact]
    public async Task Scrolling_The_ScrollHost_Vertically_Should_Change_Offset()
    {
        await SelectTab("scrollTab");

        var before = await Prop("scrollHost", "Offset");
        await ActionScroll("scrollHost", scrollVertical: 100);
        var after = await Prop("scrollHost", "Offset");

        Assert.NotEqual(before, after);
        await Find("scrollTail"); // still resolvable via search regardless of scroll position.

        await ActionScroll("scrollHost", scrollVertical: 0); // leave it clean for reruns.
    }

    // Discover-and-pin (product bug found and fixed): action scroll on bigList itself is a typed
    // cannot-execute, not the plan's speculated "one scrollVertical:100 call". ListBox is
    // ItemsControl-backed, and ItemsControlAutomationPeer.Scroll/SetScrollPercent
    // (_reference/Avalonia{-11}/.../ItemsControlAutomationPeer.cs, both lines) forward through a
    // private _scroller field that only the class's own dead Scroller property would populate -
    // so it silently no-oped (confirmed live before this fix: offset never moved, no error).
    // Fixed in ActionService.Scroll to report cannot-execute for any ItemsControlAutomationPeer
    // instead (see ActionServiceTests' matching in-proc pin). input wheel is the working
    // alternative: it raises a real PointerWheelChanged that ScrollViewer's own event handler
    // processes, independent of the broken automation-peer forwarding.
    //
    // bigList's default ItemsPanel is a VirtualizingStackPanel (ItemsControl's DefaultPanel), so
    // an unrealized item's ListBoxItem container genuinely does not exist in the visual tree -
    // search (which walks the live tree, not the ItemsSource) finds zero matches for it until the
    // panel realizes it. A single large wheel delta clamps straight to the list's bottom, which
    // realizes only the last few rows (its viewport height / row height, not the whole tail) -
    // "Item 999" (the very last item) is the one text guaranteed to land in that realized window.
    [Fact]
    public async Task Scrolling_The_Virtualized_List_Should_Realize_A_Previously_Unrealized_Item()
    {
        await SelectTab("scrollTab");

        var (scrollIsError, scrollText) = await TryAction("bigList", "scroll", args: null);
        Assert.True(scrollIsError);
        Assert.Contains("cannot-execute", scrollText, StringComparison.Ordinal);

        var before = JsonDocument.Parse(await CallText(_fx.Client, "search",
            new() { ["type"] = "ListBoxItem", ["text"] = "Item 999" })).RootElement;
        Assert.Equal(0, before.GetProperty("totalMatches").GetInt32());

        await WheelScroll("bigList", -100_000);

        var after = JsonDocument.Parse(await CallText(_fx.Client, "search",
            new() { ["type"] = "ListBoxItem", ["text"] = "Item 999" })).RootElement;
        Assert.True(after.GetProperty("totalMatches").GetInt32() > 0);

        await WheelScroll("bigList", 100_000); // leave it clean for reruns.
    }

    // Discover-and-pin: NodeRegistry.Resolve (src/XamlMcp.Avalonia/Nodes/NodeRegistry.cs) checks
    // nodeRef.SnapshotId against a single monotonic CurrentSnapshotId BEFORE ever looking at the
    // node id, so the registry's actual guarantee is stronger than "recycled containers might
    // silently resolve to the wrong item": ANY later tree/search call anywhere invalidates EVERY
    // earlier (snapshot, node) pair, deterministically, regardless of whether the underlying
    // visual (recycled or not) is still alive. Reusing a pre-scroll id after a later search is
    // therefore always a typed stale-snapshot error, never a silent wrong-item read - the fresh
    // (snapshot, node) pair from the later search resolves normally and reads the recycled
    // container's current (post-scroll) content.
    [Fact]
    public async Task Reusing_A_PreScroll_Node_Id_After_A_Later_Search_Should_Fail_As_Stale_Snapshot()
    {
        await SelectTab("scrollTab");
        await WheelScroll("bigList", 100_000); // start from a known top-of-list state.

        var (oldSnap, oldNode) = await SearchExact("ListBoxItem", "Item 0");

        await WheelScroll("bigList", -100_000);

        // This search is the "later search" that mints a fresh snapshot and invalidates oldSnap.
        var (newSnap, newNode) = await SearchExact("ListBoxItem", "Item 999");
        Assert.NotEqual(oldSnap, newSnap);

        var result = await _fx.Client.CallToolAsync("props", new Dictionary<string, object?>
        {
            ["snapshotId"] = oldSnap,
            ["nodeId"] = oldNode,
        });
        var text = result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text ?? "";
        Assert.True(result.IsError == true);
        Assert.Contains("stale-snapshot", text, StringComparison.Ordinal);

        // The fresh ref from the later search resolves fine and reads the recycled container's
        // live (post-scroll) content, not stale data.
        Assert.Equal("Item 999", await PropAt(newSnap, newNode, "Content"));

        await WheelScroll("bigList", 100_000); // leave it clean for reruns.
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

    /// <summary>
    /// Invokes the scroll pattern; scrollVertical/scrollHorizontal are percent 0..100 (the
    /// wire args ScrollViewerAutomationPeer.SetScrollPercent consumes), not a pixel/line delta.
    /// </summary>
    private async Task ActionScroll(string name, double? scrollVertical = null, double? scrollHorizontal = null)
    {
        var (snap, node) = await Find(name);
        var call = new Dictionary<string, object?>
        {
            ["snapshotId"] = snap,
            ["nodeId"] = node,
            ["pattern"] = "scroll",
            ["settleMs"] = 0,
        };
        if (scrollVertical is not null)
        {
            call["scrollVertical"] = scrollVertical;
        }

        if (scrollHorizontal is not null)
        {
            call["scrollHorizontal"] = scrollHorizontal;
        }

        await CallText(_fx.Client, "action", call);
    }

    /// <summary>
    /// Scrolls a node via a real synthesized wheel event (ScrollViewer's own PointerWheelChanged
    /// handler) instead of the scroll action pattern - the working alternative for
    /// ItemsControl-backed peers (ListBox, TreeView, ...), where action scroll is a documented
    /// cannot-execute (see the ItemsControlAutomationPeer gap noted above). Negative deltaY
    /// scrolls down; a large magnitude clamps straight to an extreme (top or bottom) in one call.
    /// </summary>
    private async Task WheelScroll(string name, double deltaY)
    {
        var (snap, node) = await Find(name);
        await CallText(_fx.Client, "input", new()
        {
            ["snapshotId"] = snap,
            ["nodeId"] = node,
            ["kind"] = "wheel",
            ["deltaY"] = deltaY,
            ["settleMs"] = 0,
        });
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

    /// <summary>
    /// Opens a top-level menu item, tolerating whatever open/toggle state a prior cell left.
    /// A routed press on a top-level MenuItem TOGGLES its submenu, so check-then-click is the
    /// only order-independent choreography; the loop absorbs one stale-state toggle.
    /// </summary>
    private async Task OpenMenu(string name)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (await Prop(name, "IsSubMenuOpen") == "True")
            {
                return;
            }

            await Click(name);
        }

        throw new InvalidOperationException($"Menu '{name}' did not open.");
    }

    /// <summary>Closes a top-level menu via its press-toggle if (and only if) it is open.</summary>
    private async Task EnsureMenuClosed(string name)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (await Prop(name, "IsSubMenuOpen") != "True")
            {
                return;
            }

            await Click(name);
        }

        throw new InvalidOperationException($"Menu '{name}' did not close.");
    }

    /// <summary>Finds a descendant of the named node by type, scoping search matches via ancestors.</summary>
    private async Task<(long Snap, int Node)> FindDescendantOf(string ancestorName, string type)
    {
        var result = JsonDocument.Parse(await CallText(_fx.Client, "search",
            new() { ["type"] = type, ["typeMatch"] = "exact" })).RootElement;
        var snap = result.GetProperty("snapshotId").GetInt64();
        foreach (var match in result.GetProperty("matches").EnumerateArray())
        {
            var node = match.GetProperty("nodeId").GetInt32();
            var ancestors = await CallText(_fx.Client, "ancestors",
                new() { ["snapshotId"] = snap, ["nodeId"] = node });
            if (ancestors.Contains($"\"name\":\"{ancestorName}\""))
            {
                return (snap, node);
            }
        }

        throw new InvalidOperationException($"No {type} descendant of '{ancestorName}' found.");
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
