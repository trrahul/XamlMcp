using System.Text.Json;
using ModelContextProtocol.Protocol;
using Xunit;
using static XamlMcp.Wpf.Tests.Live.LiveWpfMcpTests;

namespace XamlMcp.Wpf.Tests.Live;

/// <summary>Exercises WPF control semantics end-to-end through the live MCP stack.</summary>
[Collection("wpf-sample-matrix")]
public sealed class LiveWpfControlMatrixTests(WpfSampleMcpFixture fixture)
{
    private readonly WpfSampleMcpFixture _fixture = fixture;

    [Fact]
    public async Task Sample_Should_Preserve_M13_Names_And_Expose_The_Basics_Page()
    {
        await SelectTab("basicsTab");

        foreach (var name in new[]
        {
            "incrementButton", "counterText", "inputText", "toggleCheck", "rangeSlider",
            "detailsExpander", "choiceList", "openDialogButton", "dialogStatus",
            "sections", "basicsTab",
        })
        {
            _ = await Find(name);
        }
    }

    [Fact]
    public async Task Toggle_Controls_Should_Expose_Their_Distinct_Wpf_Semantics()
    {
        await SelectTab("valuesTab");
        await Action("matrixToggleButton", "toggle");
        Assert.Equal("True", await Prop("matrixToggleButton", "IsChecked"));

        await Action("triStateCheck", "toggle");
        Assert.Equal("True", await Prop("triStateCheck", "IsChecked"));
        await Action("triStateCheck", "toggle");
        Assert.Equal("", await Prop("triStateCheck", "IsChecked"));
        await Action("triStateCheck", "toggle");
        Assert.Equal("False", await Prop("triStateCheck", "IsChecked"));

        await Action("radioLarge", "select");
        Assert.Equal("True", await Prop("radioLarge", "IsChecked"));
        Assert.Equal("False", await Prop("radioSmall", "IsChecked"));
    }

    [Fact]
    public async Task Value_And_Range_Providers_Should_Mutate_Editable_Controls()
    {
        await SelectTab("valuesTab");
        await Action("valueTextBox", "value", "matrix-text");
        Assert.Equal("matrix-text", await Prop("valueTextBox", "Text"));
        await Action("passwordInput", "value", "matrix-secret");
        Assert.Equal("password:13", await Prop("passwordStatus", "Text"));
        await Action("editableCombo", "value", "Custom value");
        Assert.Equal("Custom value", await Prop("editableCombo", "Text"));
        await Action("datePicker", "value", "2026-07-19");
        Assert.Contains("2026", await Prop("datePicker", "Text"), StringComparison.Ordinal);
        var dateBefore = await Prop("datePicker", "Text");
        var invalidDate = await TryAction("datePicker", "value", "not-a-date");
        Assert.True(invalidDate.IsError);
        Assert.Contains("cannot-execute", invalidDate.Text, StringComparison.Ordinal);
        Assert.Equal(dateBefore, await Prop("datePicker", "Text"));
        await Action("valueSlider", "rangeValue", "60");
        Assert.Equal("60", await Prop("valueSlider", "Value"));
        await Action("valueScrollBar", "rangeValue", "40");
        Assert.Equal("40", await Prop("valueScrollBar", "Value"));
    }

    [Fact]
    public async Task ReadOnly_And_Disabled_Providers_Should_Reject_Without_Mutation()
    {
        await SelectTab("valuesTab");

        var readOnlyBefore = await Prop("readOnlyTextBox", "Text");
        var readOnly = await TryAction("readOnlyTextBox", "value", "changed");
        Assert.True(readOnly.IsError);
        Assert.Contains("cannot-execute", readOnly.Text, StringComparison.Ordinal);
        Assert.Equal(readOnlyBefore, await Prop("readOnlyTextBox", "Text"));

        var progressBefore = await Prop("progressBar", "Value");
        var progress = await TryAction("progressBar", "rangeValue", "60");
        Assert.True(progress.IsError);
        Assert.Contains("cannot-execute", progress.Text, StringComparison.Ordinal);
        Assert.Equal(progressBefore, await Prop("progressBar", "Value"));

        var sliderBefore = await Prop("valueSlider", "Value");
        var outOfRange = await TryAction("valueSlider", "rangeValue", "101");
        Assert.True(outOfRange.IsError);
        Assert.Contains("invalid-query", outOfRange.Text, StringComparison.Ordinal);
        Assert.Equal(sliderBefore, await Prop("valueSlider", "Value"));

        await SelectTab("basicsTab");
        var commandBefore = await Prop("commandStatus", "Text");
        var command = await TryAction("disabledCommandButton", "command");
        Assert.True(command.IsError);
        Assert.Contains("cannot-execute", command.Text, StringComparison.Ordinal);
        Assert.Equal(commandBefore, await Prop("commandStatus", "Text"));

        await SelectTab("selectionTab");
        var comboBefore = await Prop("selectionCombo", "SelectionBoxItem");
        var nonEditable = await TryAction("selectionCombo", "value", "replacement");
        Assert.True(nonEditable.IsError);
        Assert.Contains("cannot-execute", nonEditable.Text, StringComparison.Ordinal);
        Assert.Equal(comboBefore, await Prop("selectionCombo", "SelectionBoxItem"));
    }

    [Fact]
    public async Task Invoke_And_Command_Cells_Should_Have_Observable_Postconditions()
    {
        await SelectTab("basicsTab");

        var counterBefore = int.Parse(await Prop("counterText", "Text"),
            System.Globalization.CultureInfo.InvariantCulture);
        var (actionJson, snapshotId, nodeId, startedUtc, completedUtc) =
            await InvokeWithEvidence("incrementButton");
        var counterAfter = await Prop("counterText", "Text");
        var expectedCounter = (counterBefore + 1).ToString(
            System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(
            string.Equals(expectedCounter, counterAfter, StringComparison.Ordinal),
            new WpfInvokeEvidence(
                Environment.GetEnvironmentVariable("XAMLMCP_WPF_STRESS_RUN_ID")
                    ?? Guid.NewGuid().ToString("N"),
                _fixture.ProcessId,
                Environment.CurrentManagedThreadId,
                "1:before-props;2:action;3:after-props",
                snapshotId,
                nodeId,
                startedUtc,
                completedUtc,
                actionJson,
                counterBefore.ToString(System.Globalization.CultureInfo.InvariantCulture),
                counterAfter).Format(_fixture.SensitiveValues));

        var repeatBefore = int.Parse((await Prop("repeatStatus", "Text"))["repeat:".Length..],
            System.Globalization.CultureInfo.InvariantCulture);
        await Action("repeatButton", "invoke");
        Assert.Equal($"repeat:{repeatBefore + 1}", await Prop("repeatStatus", "Text"));

        await Action("commandButton", "command", commandProperty: "Command");
        Assert.Equal("command:sample-42", await Prop("commandStatus", "Text"));

        await Action("detailsExpander", "expand");
        Assert.Equal("True", await Prop("detailsExpander", "IsExpanded"));
        await Action("detailsExpander", "collapse");
        Assert.Equal("False", await Prop("detailsExpander", "IsExpanded"));

        await Action("menuFile", "expand");
        var disabledMenuBefore = await Prop("menuDisabled", "IsSubmenuOpen");
        var disabledMenu = await TryAction("menuDisabled", "invoke");
        Assert.True(disabledMenu.IsError);
        Assert.Contains("cannot-execute", disabledMenu.Text, StringComparison.Ordinal);
        Assert.Equal(disabledMenuBefore, await Prop("menuDisabled", "IsSubmenuOpen"));
        await Action("menuFile", "collapse");
    }

    [Fact]
    public async Task Hyperlink_Should_Advertise_And_Dispatch_Its_Public_Invoke_Provider()
    {
        await SelectTab("basicsTab");
        Assert.Contains("invoke", await Patterns("hyperlinkInvoke"));

        await Action("hyperlinkInvoke", "invoke");

        Assert.Equal("hyperlink:invoked", await Prop("hyperlinkStatus", "Text"));
    }

    [Fact]
    public async Task Selection_Items_Should_Respect_MultiSelect_Container_State()
    {
        await SelectTab("selectionTab");
        await Action("multiRed", "select");
        await Action("multiBlue", "addToSelection");
        Assert.Equal("True", await Prop("multiRed", "IsSelected"));
        Assert.Equal("True", await Prop("multiBlue", "IsSelected"));

        await Action("multiRed", "removeFromSelection");

        Assert.Equal("False", await Prop("multiRed", "IsSelected"));
        Assert.Equal("True", await Prop("multiBlue", "IsSelected"));
    }

    [Fact]
    public async Task Selection_Combo_Should_Discover_And_Select_An_Opened_Item()
    {
        await SelectTab("selectionTab");
        await Action("selectionCombo", "expand");
        var (snapshotId, nodeId) = await SearchExact("ComboBoxItem", "Banana");
        await CallText(_fixture.Client, "action", ActionArguments(
            snapshotId, nodeId, "select", null, null, null, null));
        await Action("selectionCombo", "collapse");

        Assert.Contains("Banana", await Prop("selectionCombo", "SelectionBoxItem"),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tree_Selection_Should_Use_Fresh_Descendants_After_Expand()
    {
        await SelectTab("selectionTab");
        await Action("docsNode", "expand");
        _ = await Find("reportsNode");
        await Action("reportsNode", "select");
        Assert.Equal("True", await Prop("reportsNode", "IsSelected"));

        await Action("docsNode", "collapse");

        Assert.Equal("False", await Prop("docsNode", "IsExpanded"));
    }

    [Fact]
    public async Task TabItem_Selection_Action_Should_Switch_The_Visible_Page()
    {
        await SelectTab("selectionTab");

        await Action("basicsTab", "select");

        Assert.Equal("True", await Prop("basicsTab", "IsSelected"));
        _ = await Find("incrementButton");
    }

    [Fact]
    public async Task Calendar_Should_Select_A_Realized_Day_Through_Its_Public_Peer()
    {
        await SelectTab("selectionTab");
        var (snapshotId, nodeId) = await SearchExact("CalendarDayButton", "20");
        await CallText(_fixture.Client, "action", ActionArguments(
            snapshotId, nodeId, "select", null, null, null, null));

        var (freshSnapshotId, freshNodeId) = await SearchExact("CalendarDayButton", "20");
        Assert.Equal("True", await PropFrom(freshSnapshotId, freshNodeId, "IsSelected"));
        Assert.Equal(
            new DateTime(2026, 7, 20),
            DateTime.Parse(
                await Prop("selectionCalendar", "SelectedDate"),
                System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Routed_Input_Click_Should_Deliver_But_Not_Claim_Button_Invoke()
    {
        await SelectTab("basicsTab");
        var before = int.Parse(await Prop("counterText", "Text"),
            System.Globalization.CultureInfo.InvariantCulture);

        var result = await Input("incrementButton", "click");

        Assert.Equal("incrementButton", result.GetProperty("targetName").GetString());
        Assert.Equal("input:pointer-up:Left", await Prop("matrixStatus", "Text"));
        Assert.Equal(
            before.ToString(System.Globalization.CultureInfo.InvariantCulture),
            await Prop("counterText", "Text"));

        await Action("incrementButton", "invoke");

        Assert.Equal(
            (before + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
            await Prop("counterText", "Text"));

        var commandBefore = await Prop("commandStatus", "Text");
        _ = await Input("disabledCommandButton", "click");
        Assert.Equal(commandBefore, await Prop("commandStatus", "Text"));
    }

    [Fact]
    public async Task Routed_Input_Move_Type_And_Key_Should_Be_Observable()
    {
        await SelectTab("popupsTab");
        var move = await Input("inputTarget", "move");
        Assert.Equal("inputTarget", move.GetProperty("targetName").GetString());
        Assert.Equal("input:move", await Prop("inputStatus", "Text"));

        await SetProp("inputTarget", "TextBox", "Text", "");
        await Input("inputTarget", "type", "abc");
        Assert.Equal("abc", await Prop("inputTarget", "Text"));
        Assert.Equal("input:type:abc", await Prop("inputStatus", "Text"));

        await Input("inputTarget", "key", key: "A");
        Assert.Equal("input:key-up:A", await Prop("inputStatus", "Text"));

        var readOnlyBefore = await Prop("inputReadOnly", "Text");
        await Input("inputReadOnly", "type", "blocked");
        Assert.Equal(readOnlyBefore, await Prop("inputReadOnly", "Text"));
        Assert.Equal("input:type:blocked", await Prop("inputStatus", "Text"));
    }

    [Fact]
    public async Task Modifier_Should_Return_A_Typed_Gap_Without_Delivery_Or_Mutation()
    {
        await SelectTab("popupsTab");
        var textBefore = await Prop("inputTarget", "Text");
        var statusBefore = await Prop("inputStatus", "Text");

        var result = await TryInput("inputTarget", "type", "modified", "control");

        Assert.True(result.IsError);
        Assert.Contains("unsupported-capability", result.Text, StringComparison.Ordinal);
        Assert.Equal(textBefore, await Prop("inputTarget", "Text"));
        Assert.Equal(statusBefore, await Prop("inputStatus", "Text"));
    }

    [Fact]
    public async Task Menu_Popup_Should_Expose_A_Fresh_Leaf_And_Invoke_It()
    {
        await SelectTab("popupsTab");
        var opened = await ObservedAction("menuFile", "expand", settleMs: 100);
        Assert.True(HasTopLevelChange(opened, "popup-opened"));
        _ = await Find("menuRun");

        await Action("menuRun", "invoke");

        Assert.Equal("menu:run", await Prop("popupStatus", "Text"));
    }

    [Fact]
    public async Task ContextMenu_Routed_Right_Click_Should_Not_Claim_Global_Gesture_State()
    {
        await SelectTab("popupsTab");
        await SetProp("popupStatus", "TextBlock", "Text", "popup:reset");

        var result = await Input("contextTarget", "click", button: "right", settleMs: 100);

        Assert.Equal("contextTarget", result.GetProperty("targetName").GetString());
        Assert.False(HasTopLevelChange(result, "popup-opened"));
        Assert.Equal(0, await CountName("contextCopy"));
        Assert.Equal("popup:reset", await Prop("popupStatus", "Text"));
    }

    [Fact]
    public async Task Popup_Combo_And_DatePicker_Should_Expose_Separate_Roots()
    {
        await SelectTab("popupsTab");
        await Action("popupCombo", "expand");
        var (comboSnapshot, comboNode) = await SearchExact("ComboBoxItem", "Banana");
        await CallText(_fixture.Client, "action", ActionArguments(
            comboSnapshot, comboNode, "select", null, null, null, null));
        await Action("popupCombo", "collapse");
        Assert.Contains("Banana", await Prop("popupCombo", "SelectionBoxItem"),
            StringComparison.Ordinal);

        await Action("popupDate", "expand");
        Assert.Equal(1, await CountExactType("Calendar"));
        await Action("popupDate", "collapse");
    }

    [Fact]
    public async Task Routed_Move_Should_Not_Claim_Automatic_ToolTip_Hover_State()
    {
        await SelectTab("popupsTab");

        await Input("toolTipTarget", "move", settleMs: 100);

        Assert.Equal("input:move", await Prop("inputStatus", "Text"));
        Assert.Equal(0, await CountExactType("ToolTip"));
    }

    [Fact]
    public async Task Popup_Transient_Open_Close_Should_Survive_Equal_Before_After_Roots()
    {
        await SelectTab("popupsTab");

        var result = await ObservedAction("transientPopupButton", "invoke", settleMs: 100);
        var status = await Prop("popupStatus", "Text");

        Assert.True(HasTopLevelChange(result, "popup-opened"), $"status={status}; {result.GetRawText()}");
        Assert.True(HasTopLevelChange(result, "popup-closed"), $"status={status}; {result.GetRawText()}");
        Assert.Equal("popup:transient-closed", status);
        Assert.Equal(0, await CountExactType("PopupRoot"));
    }

    [Fact]
    public async Task ScrollViewer_Should_Advertise_And_Execute_Bounded_Scroll()
    {
        await SelectTab("dataTab");
        Assert.Contains("scroll", await Patterns("scrollHost"));
        var extent = await Prop("scrollHost", "ExtentHeight", "ScrollViewer");
        var viewport = await Prop("scrollHost", "ViewportHeight", "ScrollViewer");

        await Action("scrollHost", "scroll", vertical: 100);
        var offset = await Prop("scrollHost", "VerticalOffset", "ScrollViewer");
        Assert.True(double.Parse(offset,
            System.Globalization.CultureInfo.InvariantCulture) > 0,
            $"offset={offset}, extent={extent}, viewport={viewport}");

        await Action("scrollHost", "scroll", vertical: 0);
        Assert.Equal("0", await Prop("scrollHost", "VerticalOffset", "ScrollViewer"));
    }

    [Fact]
    public async Task Routed_Wheel_Should_Move_The_Bounded_ScrollViewer()
    {
        await SelectTab("dataTab");
        await Action("scrollHost", "scroll", vertical: 0);

        var result = await Input("scrollHost", "wheel", deltaY: -120);

        Assert.Equal("routed", result.GetProperty("mechanism").GetString());
        var offset = double.Parse(
            await Prop("scrollHost", "VerticalOffset", "ScrollViewer"),
            System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(offset > 0, $"offset={offset}");
    }

    [Fact]
    public async Task Retained_Virtual_Item_Ref_Should_Resolve_Or_Report_StaleNode_Not_StaleSnapshot()
    {
        await SelectTab("dataTab");
        await Action("virtualList", "scroll", vertical: 0);
        var oldRef = await SearchExact("ListBoxItem", "List item 0000");

        try
        {
            await Action("virtualList", "scroll", vertical: 100);
            _ = await CountName("dataTab");
            var result = await _fixture.Client.CallToolAsync("props", new Dictionary<string, object?>
            {
                ["target"] = new { snapshotId = oldRef.SnapshotId, nodeId = oldRef.NodeId },
            });

            var text = Text(result);
            Assert.DoesNotContain("stale-snapshot", text, StringComparison.Ordinal);
            Assert.True(result.IsError == true, text);
            Assert.Contains("stale-node", text, StringComparison.Ordinal);
        }
        finally
        {
            await Action("virtualList", "scroll", vertical: 0);
        }
    }

    [Fact]
    public async Task Virtual_List_Should_Realize_The_Last_Item_Only_After_Scroll()
    {
        await SelectTab("dataTab");
        await Action("virtualList", "scroll", vertical: 0);
        Assert.Equal(0, await CountExact("ListBoxItem", "List item 0999"));

        await Action("virtualList", "scroll", vertical: 100);

        _ = await SearchExact("ListBoxItem", "List item 0999");
    }

    [Fact]
    public async Task Virtual_Tree_Should_Expose_Deep_Children_Only_After_Expand()
    {
        await SelectTab("dataTab");
        Assert.Equal(0, await CountExact("TreeViewItem", "Tree item 199"));
        var (snapshotId, nodeId) = await Find("virtualRoot");

        await CallText(_fixture.Client, "action", ActionArguments(
            snapshotId, nodeId, "expand", null, null, null, null));
        _ = await SearchExact("TreeViewItem", "Tree item 000");
        await Action("virtualTree", "scroll", vertical: 100);

        _ = await Find("virtualTreeItem199");
    }

    [Fact]
    public async Task DataGrid_Should_Realize_And_Select_The_Last_Row_After_Scroll()
    {
        await SelectTab("dataTab");
        Assert.Equal(0, await CountName("gridRow499"));
        Assert.Equal(0, await CountName("gridCell499Name"));

        await Action("matrixGrid", "scroll", vertical: 100);
        _ = await Find("gridRow499");
        _ = await Find("gridCell499Name");
        var cellPatterns = await Patterns("gridCell499Name");
        Assert.DoesNotContain("invoke", cellPatterns);
        Assert.Contains("value", cellPatterns);
        Assert.Contains("select", cellPatterns);
        var cellValue = await TryAction("gridCell499Name", "value", "replacement");
        Assert.True(cellValue.IsError);
        Assert.Contains("cannot-execute", cellValue.Text, StringComparison.Ordinal);
        Assert.Equal(1, await CountExact("TextBlock", "Grid item 499"));
        await Action("gridCell499Name", "select");
        Assert.Equal("True", await Prop("gridCell499Name", "IsSelected"));
        await Action("gridRow499", "select");

        Assert.Equal("True", await Prop("gridRow499", "IsSelected"));
    }

    [Fact]
    public async Task RichText_And_DocumentViewer_Should_Keep_Text_Outside_The_Value_Vocabulary()
    {
        await SelectTab("documentsTab");
        var richPatterns = await Patterns("richTextBox");
        Assert.DoesNotContain("value", richPatterns);
        Assert.Contains("scroll", richPatterns);
        var viewerPatterns = await Patterns("documentViewer");
        Assert.DoesNotContain("value", viewerPatterns);
        Assert.Contains("scroll", viewerPatterns);

        var richStatus = await Prop("richTextStatus", "Text");
        var richValue = await TryAction("richTextBox", "value", "replacement");
        Assert.True(richValue.IsError);
        Assert.Contains("cannot-execute", richValue.Text, StringComparison.Ordinal);
        Assert.Equal(richStatus, await Prop("richTextStatus", "Text"));

        var pageCount = await Prop("documentViewer", "PageCount", "DocumentViewerBase");
        var viewerValue = await TryAction("documentViewer", "value", "replacement");
        Assert.True(viewerValue.IsError);
        Assert.Contains("cannot-execute", viewerValue.Text, StringComparison.Ordinal);
        Assert.Equal(pageCount,
            await Prop("documentViewer", "PageCount", "DocumentViewerBase"));
    }

    [Fact]
    public async Task RichText_And_DocumentViewer_Scroll_Should_Have_Public_Postconditions()
    {
        await SelectTab("documentsTab");
        await Action("richTextBox", "scroll", vertical: 100);
        var richStatus = await Prop("richTextStatus", "Text");
        Assert.StartsWith("richtext:scroll:", richStatus, StringComparison.Ordinal);
        Assert.True(double.Parse(
            richStatus[(richStatus.LastIndexOf(':') + 1)..],
            System.Globalization.CultureInfo.InvariantCulture) > 0,
            richStatus);

        await Action("documentViewer", "scroll", vertical: 100);
        var offset = double.Parse(
            await Prop("documentViewer", "VerticalOffset", "DocumentViewer"),
            System.Globalization.CultureInfo.InvariantCulture);
        var page = int.Parse(
            await Prop("documentViewer", "MasterPageNumber", "DocumentViewerBase"),
            System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(offset > 0 || page > 1, $"offset={offset}, page={page}");
    }

    private async Task<(long SnapshotId, int NodeId)> Find(string name)
    {
        var result = JsonDocument.Parse(await CallText(_fixture.Client, "search",
            new() { ["name"] = name })).RootElement;
        var matches = result.GetProperty("matches").EnumerateArray().ToArray();
        return matches.Length == 1
            ? (result.GetProperty("snapshotId").GetInt64(), matches[0].GetProperty("nodeId").GetInt32())
            : throw new InvalidOperationException(
                $"Expected one node named '{name}', found {matches.Length}: {result.GetRawText()}");
    }

    private async Task<(long SnapshotId, int NodeId)> SearchExact(string type, string text)
    {
        var result = JsonDocument.Parse(await CallText(_fixture.Client, "search",
            new() { ["type"] = type, ["typeMatch"] = "exact", ["text"] = text })).RootElement;
        var snapshotId = result.GetProperty("snapshotId").GetInt64();
        foreach (var match in result.GetProperty("matches").EnumerateArray())
        {
            if (match.TryGetProperty("keyProps", out var keyProps)
                && keyProps.TryGetProperty("text", out var value)
                && value.GetString() == text)
            {
                return (snapshotId, match.GetProperty("nodeId").GetInt32());
            }
        }
        throw new InvalidOperationException($"No {type} has exact text '{text}'.");
    }

    private async Task<int> CountExactType(string type)
    {
        var result = JsonDocument.Parse(await CallText(_fixture.Client, "search",
            new() { ["type"] = type, ["typeMatch"] = "exact" })).RootElement;
        return result.GetProperty("totalMatches").GetInt32();
    }

    private async Task<int> CountExact(string type, string text)
    {
        var result = JsonDocument.Parse(await CallText(_fixture.Client, "search", new()
        {
            ["type"] = type,
            ["typeMatch"] = "exact",
            ["text"] = text,
        })).RootElement;
        return result.GetProperty("totalMatches").GetInt32();
    }

    private async Task<int> CountName(string name)
    {
        var result = JsonDocument.Parse(await CallText(_fixture.Client, "search",
            new() { ["name"] = name })).RootElement;
        return result.GetProperty("totalMatches").GetInt32();
    }

    private async Task<string> Prop(string name, string property, string? owner = null)
    {
        var (snapshotId, nodeId) = await Find(name);
        return await PropFrom(snapshotId, nodeId, property, owner);
    }

    private async Task<string> PropFrom(
        long snapshotId,
        int nodeId,
        string property,
        string? owner = null)
    {
        var result = JsonDocument.Parse(await CallText(_fixture.Client, "props",
            new()
            {
                ["target"] = new { snapshotId, nodeId },
                ["filter"] = property,
            })).RootElement;
        foreach (var row in result.GetProperty("properties").EnumerateArray())
        {
            if (row.GetProperty("name").GetString() == property
                && (owner is null || row.GetProperty("ownerType").GetString() == owner))
            {
                return row.GetProperty("value").TryGetProperty("text", out var value)
                    ? value.GetString() ?? ""
                    : "";
            }
        }
        return "<missing>";
    }

    private async Task<string[]> Patterns(string name)
    {
        var (snapshotId, nodeId) = await Find(name);
        var result = JsonDocument.Parse(await CallText(_fixture.Client, "props",
            new() { ["target"] = new { snapshotId, nodeId } })).RootElement;
        return result.GetProperty("patterns").EnumerateArray()
            .Select(value => value.GetString() ?? "")
            .ToArray();
    }

    private async Task Action(
        string name,
        string pattern,
        string? args = null,
        double? horizontal = null,
        double? vertical = null,
        string? commandProperty = null)
    {
        var (snapshotId, nodeId) = await Find(name);
        await CallText(_fixture.Client, "action",
            ActionArguments(snapshotId, nodeId, pattern, args, horizontal, vertical, commandProperty));
    }

    private async Task<(string Json, long SnapshotId, int NodeId, DateTime StartedUtc, DateTime CompletedUtc)>
        InvokeWithEvidence(string name)
    {
        var (snapshotId, nodeId) = await Find(name);
        var arguments = ActionArguments(snapshotId, nodeId, "invoke", null, null, null, null);
        var configuredSettle = Environment.GetEnvironmentVariable("XAMLMCP_WPF_INVOKE_SETTLE_MS");
        if (configuredSettle is not null)
        {
            if (!int.TryParse(configuredSettle, out var settleMs) || settleMs is not (0 or 100))
            {
                throw new InvalidOperationException(
                    "XAMLMCP_WPF_INVOKE_SETTLE_MS must be 0 or 100.");
            }
            arguments["settleMs"] = settleMs;
        }
        var startedUtc = DateTime.UtcNow;
        var json = await CallText(_fixture.Client, "action", arguments);
        return (json, snapshotId, nodeId, startedUtc, DateTime.UtcNow);
    }

    private async Task<(bool IsError, string Text)> TryAction(
        string name,
        string pattern,
        string? args = null)
    {
        var (snapshotId, nodeId) = await Find(name);
        var result = await _fixture.Client.CallToolAsync(
            "action", ActionArguments(snapshotId, nodeId, pattern, args, null, null, null));
        return (result.IsError == true, Text(result));
    }

    private async Task<JsonElement> Input(
        string name,
        string kind,
        string? text = null,
        string button = "left",
        double deltaY = 0,
        string? key = null,
        string modifiers = "",
        int settleMs = 0)
    {
        var (snapshotId, nodeId) = await Find(name);
        var arguments = new Dictionary<string, object?>
        {
            ["target"] = new { snapshotId, nodeId },
            ["kind"] = kind,
            ["button"] = button,
            ["deltaY"] = deltaY,
            ["modifiers"] = modifiers,
            ["settleMs"] = settleMs,
        };
        if (text is not null) arguments["text"] = text;
        if (key is not null) arguments["key"] = key;
        return JsonDocument.Parse(await CallText(_fixture.Client, "input", arguments))
            .RootElement.Clone();
    }

    private async Task<(bool IsError, string Text)> TryInput(
        string name,
        string kind,
        string? text = null,
        string modifiers = "")
    {
        var (snapshotId, nodeId) = await Find(name);
        var result = await _fixture.Client.CallToolAsync("input", new Dictionary<string, object?>
        {
            ["target"] = new { snapshotId, nodeId },
            ["kind"] = kind,
            ["text"] = text,
            ["modifiers"] = modifiers,
            ["settleMs"] = 0,
        });
        return (result.IsError == true, Text(result));
    }

    private Task SelectTab(string name)
        => SetProp(name, null, "IsSelected", "true", "boolean");

    private async Task<JsonElement> ObservedAction(
        string name,
        string pattern,
        int settleMs)
    {
        var (snapshotId, nodeId) = await Find(name);
        var arguments = ActionArguments(snapshotId, nodeId, pattern, null, null, null, null);
        arguments["settleMs"] = settleMs;
        return JsonDocument.Parse(await CallText(_fixture.Client, "action", arguments))
            .RootElement.Clone();
    }

    private static bool HasTopLevelChange(JsonElement result, string kind)
        => result.TryGetProperty("digest", out var digest)
           && digest.GetProperty("topLevelChanges").EnumerateArray()
               .Any(change => change.GetProperty("kind").GetString() == kind);

    private async Task SetProp(
        string name,
        string? owner,
        string property,
        string value,
        string valueKind = "string")
    {
        var (snapshotId, nodeId) = await Find(name);
        var arguments = new Dictionary<string, object?>
        {
            ["target"] = new { snapshotId, nodeId },
            ["name"] = property,
            ["value"] = value,
            ["valueKind"] = valueKind,
            ["settleMs"] = 0,
        };
        if (owner is not null)
        {
            arguments["owner"] = owner;
        }
        await CallText(_fixture.Client, "set-prop", arguments);
    }

    private static Dictionary<string, object?> ActionArguments(
        long snapshotId,
        int nodeId,
        string pattern,
        string? args,
        double? horizontal,
        double? vertical,
        string? commandProperty)
    {
        var result = new Dictionary<string, object?>
        {
            ["target"] = new { snapshotId, nodeId },
            ["pattern"] = pattern,
            ["settleMs"] = 0,
        };
        if (args is not null) result["args"] = args;
        if (horizontal is not null) result["scrollHorizontal"] = horizontal;
        if (vertical is not null) result["scrollVertical"] = vertical;
        if (commandProperty is not null) result["commandProperty"] = commandProperty;
        return result;
    }
}
