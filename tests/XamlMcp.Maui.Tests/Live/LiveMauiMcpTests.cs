using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace XamlMcp.Maui.Tests.Live;

[Collection(MauiLiveCollection.Name)]
public sealed class LiveMauiMcpTests
{
    [MauiDesktopFact]
    public async Task Real_Mcp_Client_Should_Drive_The_Maui_Logical_Surface()
    {
        await using var host = await MauiProcessFixture.StartAsync(connect: false);
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "xamlmcp-maui-live",
            Command = "dotnet",
            Arguments = [MauiProcessFixture.ServerOutputPath(), "--enable-driver"],
            EnvironmentVariables = new Dictionary<string, string?>
            {
                ["XAML_MCP_DIR"] = host.DiscoveryDirectory,
            },
        });
        await using var client = await McpClient.CreateAsync(transport);

        var apps = await CallText(client, "list-apps");
        Assert.Contains($"\"pid\":{host.Process.Id}", apps.Replace(" ", ""), StringComparison.Ordinal);
        var listed = JsonDocument.Parse(apps).RootElement.GetProperty("apps").EnumerateArray()
            .Single(item => item.GetProperty("pid").GetInt32() == host.Process.Id);
        var instanceId = listed.GetProperty("instanceId").GetString()!;
        var attached = await CallText(client, "attach", new() { ["pid"] = host.Process.Id });
        Assert.Contains("\"frameworkId\":\"maui\"", attached.Replace(" ", ""), StringComparison.Ordinal);
        attached = await CallText(client, "attach", new() { ["instanceId"] = instanceId });
        Assert.Contains("\"frameworkId\":\"maui\"", attached.Replace(" ", ""), StringComparison.Ordinal);

        var tree = JsonDocument.Parse(await CallText(
            client, "tree", new() { ["scope"] = "logical" })).RootElement.Clone();
        var snapshotId = tree.GetProperty("snapshotId").GetInt64();
        var entryId = LiveMauiAgentTests.RequireNodeId(tree, "nameEntry");

        Assert.Contains("nameEntry", await CallText(
            client, "search", new() { ["name"] = "nameEntry" }), StringComparison.Ordinal);
        tree = JsonDocument.Parse(await CallText(
            client, "tree", new() { ["scope"] = "logical" })).RootElement.Clone();
        snapshotId = tree.GetProperty("snapshotId").GetInt64();
        entryId = LiveMauiAgentTests.RequireNodeId(tree, "nameEntry");
        var labelId = LiveMauiAgentTests.RequireNodeId(tree, "statusLabel");
        var buttonId = LiveMauiAgentTests.RequireNodeId(tree, "runButton");
        var toggleId = LiveMauiAgentTests.RequireNodeId(tree, "toggleCheck");
        var statusId = LiveMauiAgentTests.RequireNodeId(tree, "statusLabel");

        Assert.Contains("\"name\":\"Text\"", (await CallText(
            client, "props", Ref(snapshotId, entryId, new() { ["filter"] = "Text" }))).Replace(" ", ""),
            StringComparison.Ordinal);
        Assert.Contains("live-mcp", await CallText(client, "set-prop", Ref(snapshotId, entryId, new()
        {
            ["name"] = "Text",
            ["value"] = "live-mcp",
            ["observe"] = true,
        })), StringComparison.Ordinal);
        await CallText(client, "set-prop", Ref(snapshotId, entryId, new()
        {
            ["name"] = "Text",
            ["unset"] = true,
            ["observe"] = true,
        }));
        Assert.Contains("FixturePadding", await CallText(
            client, "resources", Ref(snapshotId, entryId)), StringComparison.Ordinal);
        Assert.Contains("VisualState", await CallText(
            client, "styles", Ref(snapshotId, statusId)), StringComparison.Ordinal);

        await CallText(client, "action", Ref(snapshotId, buttonId, new()
        {
            ["pattern"] = "command",
            ["observe"] = true,
        }));
        Assert.Contains("Ran: from-sample", await CallText(
            client, "props", Ref(snapshotId, labelId, new() { ["filter"] = "Text" })),
            StringComparison.Ordinal);
        Assert.Contains("toggle", await CallText(client, "action", Ref(snapshotId, toggleId, new()
        {
            ["pattern"] = "toggle",
            ["observe"] = false,
        })), StringComparison.Ordinal);
        var windows = JsonDocument.Parse(await CallText(client, "window-list")).RootElement;
        var appWindow = windows.EnumerateArray().First();
        await CallText(client, "window-act", new()
        {
            ["windowRef"] = appWindow.GetProperty("windowRef").GetString(),
            ["action"] = "activate",
        });
        Assert.Contains("raw", await CallText(client, "input", Ref(snapshotId, entryId, new()
        {
            ["kind"] = "click",
            ["mechanism"] = "raw",
            ["observe"] = false,
        })), StringComparison.Ordinal);

        var screenshot = await client.CallToolAsync("screenshot");
        Assert.False(screenshot.IsError == true);
        Assert.Contains("pixelWidth", Text(screenshot), StringComparison.Ordinal);

        var assets = JsonDocument.Parse(await CallText(client, "assets")).RootElement;
        var assetUri = Assert.Single(assets.GetProperty("assets").EnumerateArray()
            .Select(item => item.GetString()!), value =>
                value.EndsWith("xamlmcp-fixture.txt", StringComparison.Ordinal));
        Assert.Contains("XamlMcp MAUI packaged asset fixture.", await CallText(
            client, "open-asset", new() { ["uri"] = assetUri }), StringComparison.Ordinal);
    }

    internal static async Task<string> CallText(
        McpClient client, string tool, Dictionary<string, object?>? arguments = null)
    {
        var result = await client.CallToolAsync(tool, arguments);
        Assert.False(result.IsError == true, $"{tool} failed: {Text(result)}");
        return Text(result);
    }

    internal static string Text(CallToolResult result)
        => result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text ?? "";

    internal static Dictionary<string, object?> Ref(
        long snapshotId, int nodeId, Dictionary<string, object?>? rest = null)
    {
        var arguments = rest ?? new Dictionary<string, object?>();
        arguments["snapshotId"] = snapshotId;
        arguments["nodeId"] = nodeId;
        return arguments;
    }
}
