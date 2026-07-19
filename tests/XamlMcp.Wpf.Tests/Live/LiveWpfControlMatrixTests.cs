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

    private async Task<(long SnapshotId, int NodeId)> Find(string name)
    {
        var result = JsonDocument.Parse(await CallText(_fixture.Client, "search",
            new() { ["name"] = name })).RootElement;
        var matches = result.GetProperty("matches").EnumerateArray().ToArray();
        return matches.Length == 1
            ? (result.GetProperty("snapshotId").GetInt64(), matches[0].GetProperty("nodeId").GetInt32())
            : throw new InvalidOperationException(
                $"Expected one node named '{name}', found {matches.Length}.");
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

    private Task SelectTab(string name) => Action(name, "select");

    private async Task SetProp(
        string name,
        string owner,
        string property,
        string value,
        string valueKind = "string")
    {
        var (snapshotId, nodeId) = await Find(name);
        await CallText(_fixture.Client, "set-prop", new()
        {
            ["snapshotId"] = snapshotId,
            ["nodeId"] = nodeId,
            ["owner"] = owner,
            ["name"] = property,
            ["value"] = value,
            ["valueKind"] = valueKind,
            ["settleMs"] = 0,
        });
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
