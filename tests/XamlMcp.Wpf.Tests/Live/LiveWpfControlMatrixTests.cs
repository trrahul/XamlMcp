using System.Text.Json;
using ModelContextProtocol.Protocol;
using Xunit;
using static XamlMcp.Wpf.Tests.Live.LiveWpfMcpTests;

namespace XamlMcp.Wpf.Tests.Live;

/// <summary>M16 control semantics through McpClient, server, pipe, agent, and WpfSampleApp.</summary>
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

        await SelectTab("basicsTab");
        var commandBefore = await Prop("commandStatus", "Text");
        var command = await TryAction("disabledCommandButton", "command");
        Assert.True(command.IsError);
        Assert.Contains("cannot-execute", command.Text, StringComparison.Ordinal);
        Assert.Equal(commandBefore, await Prop("commandStatus", "Text"));
    }

    [Fact]
    public async Task Invoke_And_Command_Cells_Should_Have_Observable_Postconditions()
    {
        await SelectTab("basicsTab");

        var counterBefore = int.Parse(await Prop("counterText", "Text"),
            System.Globalization.CultureInfo.InvariantCulture);
        await Action("incrementButton", "invoke");
        Assert.Equal((counterBefore + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
            await Prop("counterText", "Text"));

        var repeatBefore = int.Parse((await Prop("repeatStatus", "Text"))["repeat:".Length..],
            System.Globalization.CultureInfo.InvariantCulture);
        await Action("repeatButton", "invoke");
        Assert.Equal($"repeat:{repeatBefore + 1}", await Prop("repeatStatus", "Text"));

        await Action("commandButton", "command", commandProperty: "Command");
        Assert.Equal("command:sample-42", await Prop("commandStatus", "Text"));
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

    private async Task<string> Prop(string name, string property)
    {
        var (snapshotId, nodeId) = await Find(name);
        return await PropFrom(snapshotId, nodeId, property);
    }

    private async Task<string> PropFrom(long snapshotId, int nodeId, string property)
    {
        var result = JsonDocument.Parse(await CallText(_fixture.Client, "props",
            new()
            {
                ["snapshotId"] = snapshotId,
                ["nodeId"] = nodeId,
                ["filter"] = property,
            })).RootElement;
        foreach (var row in result.GetProperty("properties").EnumerateArray())
        {
            if (row.GetProperty("name").GetString() == property)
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
            new() { ["snapshotId"] = snapshotId, ["nodeId"] = nodeId })).RootElement;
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
        string modifiers = "")
    {
        var (snapshotId, nodeId) = await Find(name);
        var arguments = new Dictionary<string, object?>
        {
            ["snapshotId"] = snapshotId,
            ["nodeId"] = nodeId,
            ["kind"] = kind,
            ["button"] = button,
            ["deltaY"] = deltaY,
            ["modifiers"] = modifiers,
            ["settleMs"] = 0,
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
            ["snapshotId"] = snapshotId,
            ["nodeId"] = nodeId,
            ["kind"] = kind,
            ["text"] = text,
            ["modifiers"] = modifiers,
            ["settleMs"] = 0,
        });
        return (result.IsError == true, Text(result));
    }

    private Task SelectTab(string name)
        => SetProp(name, null, "IsSelected", "true", "boolean");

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
            ["snapshotId"] = snapshotId,
            ["nodeId"] = nodeId,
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
            ["snapshotId"] = snapshotId,
            ["nodeId"] = nodeId,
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
