using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace XamlMcp.Maui.Tests.Live;

[Collection(AndroidLiveCollection.Name)]
public sealed class LiveMauiAndroidMcpTests(AndroidAdbFixture fixture)
{
    [AndroidLiveFact]
    public async Task Real_Mcp_Client_Should_Attach_And_Drive_The_Android_Agent()
    {
        await fixture.DisconnectAsync();
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "xamlmcp-maui-android-live",
            Command = "dotnet",
            Arguments =
            [
                fixture.ServerOutputPath(),
                "--android-package", AndroidAdbFixture.PackageId,
                "--android-device", fixture.Serial,
            ],
        });
        await using var client = await McpClient.CreateAsync(transport);

        var tools = await client.ListToolsAsync();
        Assert.DoesNotContain(tools, tool => tool.Name is
            "window-list" or "window-act" or "dialog-wait" or "dialog-act");

        var appsText = await CallText(client, "list-apps");
        Assert.DoesNotContain(fixture.Descriptor.Token, appsText, StringComparison.Ordinal);
        Assert.DoesNotContain("android-agent.json", appsText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("run-as", appsText, StringComparison.OrdinalIgnoreCase);
        var app = Assert.Single(JsonDocument.Parse(appsText).RootElement
            .GetProperty("apps").EnumerateArray());
        Assert.Equal("android", app.GetProperty("platform").GetString());
        Assert.Equal(AndroidAdbFixture.PackageId, app.GetProperty("package").GetString());
        var instanceId = app.GetProperty("instanceId").GetString()!;

        var attached = await CallText(
            client, "attach", new() { ["instanceId"] = instanceId });
        Assert.Contains("\"frameworkId\":\"maui\"", attached.Replace(" ", ""),
            StringComparison.Ordinal);
        Assert.DoesNotContain(fixture.Descriptor.Token, attached, StringComparison.Ordinal);
        Assert.DoesNotContain("android-agent.json", attached, StringComparison.OrdinalIgnoreCase);

        var tree = JsonDocument.Parse(await CallText(
            client, "tree", new() { ["scope"] = "logical" })).RootElement.Clone();
        var snapshot = tree.GetProperty("snapshotId").GetInt64();
        var entry = LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "nameEntry");
        var button = LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "runButton");
        var status = LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "statusLabel");
        var mutation = LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "mutationButton");
        var marker = LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "renderMarker");

        Assert.Contains("nameEntry", await CallText(
            client, "search", new() { ["name"] = "nameEntry" }), StringComparison.Ordinal);
        var classSearch = JsonDocument.Parse(await CallText(
            client, "search", new() { ["styleClass"] = "fixtureClass" })).RootElement;
        Assert.Equal("statusLabel", Assert.Single(classSearch.GetProperty("matches")
            .EnumerateArray()).GetProperty("name").GetString());
        tree = JsonDocument.Parse(await CallText(
            client, "tree", new() { ["scope"] = "logical" })).RootElement.Clone();
        snapshot = tree.GetProperty("snapshotId").GetInt64();
        entry = LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "nameEntry");
        button = LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "runButton");
        status = LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "statusLabel");
        mutation = LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "mutationButton");
        marker = LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "renderMarker");

        var ancestors = JsonDocument.Parse(await CallText(
            client, "ancestors", Ref(snapshot, entry))).RootElement;
        Assert.NotEmpty(ancestors.GetProperty("ancestors").EnumerateArray());
        Assert.Contains("Text", await CallText(
            client, "props", Ref(snapshot, entry, new() { ["filter"] = "Text" })),
            StringComparison.Ordinal);
        Assert.Contains("StyleClass", await CallText(
            client, "styles", Ref(snapshot, status)), StringComparison.Ordinal);
        Assert.Contains("VisualState", await CallText(
            client, "styles", Ref(snapshot, status)), StringComparison.Ordinal);
        Assert.Contains("FixturePadding", await CallText(
            client, "resources", Ref(snapshot, status)), StringComparison.Ordinal);

        var set = JsonDocument.Parse(await CallText(
            client, "set-prop", Ref(snapshot, entry, new()
            {
                ["name"] = "Text",
                ["value"] = "mcp-android",
                ["settleMs"] = 0,
                ["pixelHash"] = AndroidScreenshotExpectation.Current,
            }))).RootElement;
        Assert.True(set.GetProperty("digest").GetProperty("propertyChangesTotal").GetInt32() > 0);
        var setDigest = set.GetProperty("digest");
        if (AndroidScreenshotExpectation.Current)
        {
            Assert.NotEmpty(setDigest.GetProperty("renderChanged").EnumerateArray());
        }
        else
        {
            Assert.False(setDigest.TryGetProperty("renderChanged", out _));
        }
        Assert.Contains("mcp-android", await CallText(
            client, "props", Ref(snapshot, entry, new() { ["filter"] = "Text" })),
            StringComparison.Ordinal);

        Assert.Contains("routed", await CallText(client, "input", Ref(snapshot, button, new()
        {
            ["kind"] = "click",
            ["mechanism"] = "routed",
            ["observe"] = false,
        })), StringComparison.Ordinal);
        Assert.Contains("Ran: from-android", await CallText(
            client, "props", Ref(snapshot, status, new() { ["filter"] = "Text" })),
            StringComparison.Ordinal);

        var command = JsonDocument.Parse(await CallText(
            client, "action", Ref(snapshot, button, new()
            {
                ["pattern"] = "command",
                ["settleMs"] = 0,
            }))).RootElement;
        Assert.Equal(0, command.GetProperty("digest").GetProperty("settleMs").GetInt32());
        Assert.Contains("command", command.GetProperty("pattern").GetString(),
            StringComparison.Ordinal);

        Assert.Contains("value", await CallText(client, "action", Ref(snapshot, entry, new()
        {
            ["pattern"] = "value",
            ["args"] = "mcp-action-value",
            ["observe"] = false,
        })), StringComparison.Ordinal);
        Assert.Contains("mcp-action-value", await CallText(
            client, "props", Ref(snapshot, entry, new() { ["filter"] = "Text" })),
            StringComparison.Ordinal);

        var screenshotExpected = AndroidScreenshotExpectation.Current;
        var screenshot = await client.CallToolAsync("screenshot");
        var nodeScreenshot = await client.CallToolAsync(
            "screenshot", Ref(snapshot, marker));
        if (screenshotExpected)
        {
            Assert.False(screenshot.IsError == true, Text(screenshot));
            Assert.Equal("image/png",
                Assert.Single(screenshot.Content.OfType<ImageContentBlock>()).MimeType);
            Assert.False(nodeScreenshot.IsError == true, Text(nodeScreenshot));
            Assert.Equal("image/png",
                Assert.Single(nodeScreenshot.Content.OfType<ImageContentBlock>()).MimeType);
        }
        else
        {
            Assert.True(screenshot.IsError == true,
                $"screenshot unexpectedly succeeded: {Text(screenshot)}");
            Assert.Contains("unsupported-capability", Text(screenshot),
                StringComparison.Ordinal);
            Assert.True(nodeScreenshot.IsError == true,
                $"node screenshot unexpectedly succeeded: {Text(nodeScreenshot)}");
            Assert.Contains("unsupported-capability", Text(nodeScreenshot),
                StringComparison.Ordinal);
        }

        await AssertError(client, "input", new()
        {
            ["kind"] = "key",
            ["key"] = "left",
            ["mechanism"] = "raw",
            ["observe"] = false,
        }, "unsupported-capability");
        await AssertError(client, "pseudo-class", Ref(snapshot, entry, new()
        {
            ["name"] = ":pressed",
            ["on"] = true,
            ["observe"] = false,
        }), "unsupported-capability");
        await AssertError(client, "tree", new() { ["scope"] = "native" },
            "unsupported-capability");

        var assets = JsonDocument.Parse(await CallText(client, "assets")).RootElement;
        var assetUri = Assert.Single(assets.GetProperty("assets").EnumerateArray()
            .Select(value => value.GetString()!), value =>
                value.EndsWith("xamlmcp-fixture.txt", StringComparison.Ordinal));
        Assert.Contains("Android packaged asset fixture", await CallText(
            client, "open-asset", new() { ["uri"] = assetUri }), StringComparison.Ordinal);
        await AssertError(client, "open-asset", new()
        {
            ["uri"] = assetUri,
            ["maxBytes"] = 1,
        }, "too-large");

        var observed = JsonDocument.Parse(await CallText(
            client, "action", Ref(snapshot, mutation, new()
            {
                ["pattern"] = "command",
                ["settleMs"] = 0,
                ["snapshot"] = "window",
            }))).RootElement;
        var digest = observed.GetProperty("digest");
        Assert.True(
            digest.GetProperty("nodesAddedTotal").GetInt32()
            + digest.GetProperty("nodesRemovedTotal").GetInt32() > 0);
        var observedTree = observed.GetProperty("snapshot").GetProperty("tree");
        Assert.True(observedTree.GetProperty("snapshotId").GetInt64() > snapshot);
        Assert.NotEmpty(observedTree.GetProperty("roots").EnumerateArray());
    }

    private static async Task<string> CallText(
        McpClient client,
        string tool,
        Dictionary<string, object?>? arguments = null)
    {
        var result = await client.CallToolAsync(tool, arguments);
        Assert.False(result.IsError == true, $"{tool} failed: {Text(result)}");
        return Text(result);
    }

    private static string Text(CallToolResult result)
        => result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text ?? "";

    private static async Task AssertError(
        McpClient client,
        string tool,
        Dictionary<string, object?> arguments,
        string code)
    {
        var result = await client.CallToolAsync(tool, arguments);
        Assert.True(result.IsError == true, $"{tool} unexpectedly succeeded: {Text(result)}");
        Assert.Contains(code, Text(result), StringComparison.Ordinal);
    }

    private static Dictionary<string, object?> Ref(
        long snapshot,
        int node,
        Dictionary<string, object?>? rest = null)
    {
        var arguments = rest ?? new Dictionary<string, object?>();
        arguments["target"] = new { snapshotId = snapshot, nodeId = node };
        return arguments;
    }
}
