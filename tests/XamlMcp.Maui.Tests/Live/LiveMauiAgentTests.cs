using System.Text.Json;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Maui.Tests.Live;

[Collection(MauiLiveCollection.Name)]
public sealed class LiveMauiAgentTests
{
    [MauiDesktopFact]
    public async Task Real_Maui_Process_Should_Exercise_The_Logical_Agent_Surface()
    {
        await using var host = await MauiProcessFixture.StartAsync();
        var capabilities = await host.CallResultAsync("getCapabilities");
        Assert.Equal("maui", capabilities.GetProperty("frameworkId").GetString());
        var tools = capabilities.GetProperty("tools");
        Assert.True(tools.GetProperty("screenshot").GetBoolean());
        Assert.True(tools.GetProperty("input").GetBoolean());
        Assert.True(tools.GetProperty("input-raw").GetBoolean());
        var tree = await host.CallResultAsync("getTree", new TreeRequest { Scope = "logical" });
        var snapshotId = tree.GetProperty("snapshotId").GetInt64();
        var entryId = RequireNodeId(tree, "nameEntry");

        var search = await host.CallResultAsync("search", new SearchRequest { Name = "nameEntry" });
        Assert.Single(search.GetProperty("matches").EnumerateArray());
        tree = await host.CallResultAsync("getTree", new TreeRequest { Scope = "logical" });
        snapshotId = tree.GetProperty("snapshotId").GetInt64();
        entryId = RequireNodeId(tree, "nameEntry");
        var labelId = RequireNodeId(tree, "statusLabel");
        var buttonId = RequireNodeId(tree, "runButton");

        var screenshot = await host.CallResultAsync("screenshot", new ScreenshotRequest
        {
            Target = Target(snapshotId, entryId),
        });
        Assert.Equal("png", screenshot.GetProperty("format").GetString());
        Assert.True(screenshot.GetProperty("pixelWidth").GetInt32() > 0);

        await host.CallResultAsync("invokeAction", new ActionRequest
        {
            Target = Target(snapshotId, buttonId),
            Pattern = "invoke",
            Observe = new ObserveOptionsDto { Enabled = false },
        });
        var invokedProps = await host.CallResultAsync("getProps", new PropsRequest
        {
            Target = Target(snapshotId, labelId),
            Filter = "Text",
        });
        Assert.Contains(invokedProps.GetProperty("properties").EnumerateArray(),
            row => row.GetProperty("name").GetString() == "Text"
                && row.GetProperty("value").GetProperty("text").GetString() == "Ran: from-sample");

        await host.CallResultAsync("input", new InputRequest
        {
            Target = Target(snapshotId, entryId),
            Kind = "click",
            Mechanism = "raw",
            Observe = new ObserveOptionsDto { Enabled = false },
        });
        await host.CallResultAsync("input", new InputRequest
        {
            Target = Target(snapshotId, entryId),
            Kind = "key",
            Key = "A",
            Modifiers = "control",
            Mechanism = "raw",
            Observe = new ObserveOptionsDto { Enabled = false },
        });
        await host.CallResultAsync("input", new InputRequest
        {
            Target = Target(snapshotId, entryId),
            Kind = "type",
            Text = "raw-live",
            Mechanism = "raw",
            Observe = new ObserveOptionsDto { Enabled = false },
        });
        await Task.Delay(250);
        var inputProps = await host.CallResultAsync("getProps", new PropsRequest
        {
            Target = Target(snapshotId, entryId),
            Filter = "Text",
        });
        Assert.Contains(inputProps.GetProperty("properties").EnumerateArray(),
            row => row.GetProperty("name").GetString() == "Text"
                && row.GetProperty("value").GetProperty("text").GetString() == "raw-live");

        var written = await host.CallResultAsync("setProp", new SetPropRequest
        {
            Target = Target(snapshotId, entryId),
            Name = "Text",
            Value = new ValueDto(ValueKind.String, "live-maui", null, null, false),
            Observe = new ObserveOptionsDto { Enabled = false },
        });
        Assert.Equal("live-maui", written.GetProperty("effectiveValue").GetProperty("text").GetString());
        await host.CallResultAsync("setProp", new SetPropRequest
        {
            Target = Target(snapshotId, entryId),
            Name = "Text",
            Value = new ValueDto(ValueKind.Unset, null, null, null, false),
            Observe = new ObserveOptionsDto { Enabled = false },
        });

        var resources = await host.CallResultAsync(
            "getResources", new ResourcesRequest { Target = Target(snapshotId, entryId) });
        Assert.Contains(resources.GetProperty("resources").EnumerateArray(),
            row => row.GetProperty("key").GetString() == "FixturePadding");
        Assert.Contains(resources.GetProperty("resources").EnumerateArray(),
            row => row.GetProperty("key").GetString() == "AppAccentColor");

        await host.CallResultAsync("invokeAction", new ActionRequest
        {
            Target = Target(snapshotId, buttonId),
            Pattern = "command",
            Observe = new ObserveOptionsDto { Enabled = false },
        });
        var props = await host.CallResultAsync("getProps", new PropsRequest
        {
            Target = Target(snapshotId, labelId),
            Filter = "Text",
        });
        Assert.Contains(props.GetProperty("properties").EnumerateArray(),
            row => row.GetProperty("name").GetString() == "Text"
                && row.GetProperty("value").GetProperty("text").GetString() == "Ran: from-sample");
    }

    private static TargetDto Target(long snapshotId, int nodeId)
        => new() { SnapshotId = snapshotId, NodeId = nodeId };

    internal static int RequireNodeId(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("name", out var nodeName)
                && nodeName.GetString() == name
                && element.TryGetProperty("nodeId", out var nodeId))
            {
                return nodeId.GetInt32();
            }
            foreach (var property in element.EnumerateObject())
            {
                try { return RequireNodeId(property.Value, name); }
                catch (InvalidOperationException) { }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in element.EnumerateArray())
            {
                try { return RequireNodeId(child, name); }
                catch (InvalidOperationException) { }
            }
        }
        throw new InvalidOperationException($"Node '{name}' was not found.");
    }
}
