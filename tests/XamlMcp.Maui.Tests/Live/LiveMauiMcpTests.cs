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
            Arguments = [MauiProcessFixture.ServerOutputPath()],
            EnvironmentVariables = new Dictionary<string, string?>
            {
                ["XAML_MCP_DIR"] = host.DiscoveryDirectory,
            },
        });
        await using var client = await McpClient.CreateAsync(transport);

        var apps = await CallText(client, "list-apps");
        Assert.Contains($"\"pid\":{host.Process.Id}", apps.Replace(" ", ""), StringComparison.Ordinal);
        var attached = await CallText(client, "attach", new() { ["pid"] = host.Process.Id });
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

        Assert.Contains("\"name\":\"Text\"", (await CallText(
            client, "props", Ref(snapshotId, entryId, new() { ["filter"] = "Text" }))).Replace(" ", ""),
            StringComparison.Ordinal);
        Assert.Contains("live-mcp", await CallText(client, "set-prop", Ref(snapshotId, entryId, new()
        {
            ["name"] = "Text",
            ["value"] = "live-mcp",
            ["observe"] = false,
        })), StringComparison.Ordinal);
        await CallText(client, "set-prop", Ref(snapshotId, entryId, new()
        {
            ["name"] = "Text",
            ["unset"] = true,
            ["observe"] = false,
        }));
        Assert.Contains("FixturePadding", await CallText(
            client, "resources", Ref(snapshotId, entryId)), StringComparison.Ordinal);

        await CallText(client, "action", Ref(snapshotId, buttonId, new()
        {
            ["pattern"] = "command",
            ["observe"] = false,
        }));
        Assert.Contains("Ran: from-sample", await CallText(
            client, "props", Ref(snapshotId, labelId, new() { ["filter"] = "Text" })),
            StringComparison.Ordinal);

        var screenshot = await client.CallToolAsync("screenshot");
        Assert.True(screenshot.IsError == true);
        Assert.Contains("unsupported-capability", Text(screenshot), StringComparison.Ordinal);
    }

    private static async Task<string> CallText(
        McpClient client, string tool, Dictionary<string, object?>? arguments = null)
    {
        var result = await client.CallToolAsync(tool, arguments);
        Assert.False(result.IsError == true, $"{tool} failed: {Text(result)}");
        return Text(result);
    }

    private static string Text(CallToolResult result)
        => result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text ?? "";

    private static Dictionary<string, object?> Ref(
        long snapshotId, int nodeId, Dictionary<string, object?>? rest = null)
    {
        var arguments = rest ?? new Dictionary<string, object?>();
        arguments["snapshotId"] = snapshotId;
        arguments["nodeId"] = nodeId;
        return arguments;
    }
}
