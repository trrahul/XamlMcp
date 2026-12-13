using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace XamlMcp.WinUI.Tests.Live;

[Collection(LiveWinUiCollection.Name)]
public sealed class LiveWinUiMcpTests
{
    private static readonly string[] ExpectedTools =
    [
        "list-apps", "attach", "detach", "tree", "search", "ancestors", "props", "set-prop",
        "styles", "bindings", "failures", "resources", "pseudo-class", "pseudo-classes", "screenshot", "wait-for", "hit-test", "input", "action",
        "assets", "open-asset",
    ];

    [Fact]
    public async Task Real_Mcp_Client_Should_Drive_The_Unpackaged_WinUi_Agent()
    {
        await using var host = await WinUiProcessFixture.StartAsync(connect: false);
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "xamlmcp-winui-live",
            Command = "dotnet",
            Arguments = [WinUiProcessFixture.ServerOutputPath()],
            EnvironmentVariables = new Dictionary<string, string?>
            {
                ["XAML_MCP_DIR"] = host.DiscoveryDirectory,
            },
        });
        await using var client = await McpClient.CreateAsync(transport);

        var tools = await client.ListToolsAsync();
        Assert.Equal(ExpectedTools.Order(StringComparer.Ordinal),
            tools.Select(tool => tool.Name).Order(StringComparer.Ordinal));

        var apps = await CallText(client, "list-apps");
        Assert.Contains($"\"pid\":{host.Process.Id}", apps.Replace(" ", ""), StringComparison.Ordinal);
        Assert.DoesNotContain(host.Instance.Token, apps, StringComparison.Ordinal);
        Assert.DoesNotContain(host.Instance.PipeName, apps, StringComparison.Ordinal);

        var attach = await CallText(client, "attach", new() { ["pid"] = host.Process.Id });
        Assert.Contains("\"frameworkId\":\"winui\"", attach.Replace(" ", ""), StringComparison.Ordinal);

        JsonElement tree = default;
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        do
        {
            tree = JsonDocument.Parse(await CallText(client, "tree")).RootElement.Clone();
            if (TryNodeId(tree, "counterText") is not null) break;
            await Task.Delay(50);
        } while (DateTime.UtcNow < deadline);

        var snapshotId = tree.GetProperty("snapshotId").GetInt64();
        var counter = RequireNodeId(tree, "counterText");
        var increment = RequireNodeId(tree, "incrementButton");

        Assert.Contains("counterText", await CallText(client, "search", new() { ["name"] = "counterText" }),
            StringComparison.Ordinal);
        tree = JsonDocument.Parse(await CallText(client, "tree")).RootElement.Clone();
        snapshotId = tree.GetProperty("snapshotId").GetInt64();
        counter = RequireNodeId(tree, "counterText");
        increment = RequireNodeId(tree, "incrementButton");

        var ancestors = JsonDocument.Parse(
            await CallText(client, "ancestors", Ref(snapshotId, counter))).RootElement;
        Assert.NotEmpty(ancestors.GetProperty("ancestors").EnumerateArray());
        Assert.Contains("\"name\":\"Text\"",
            (await CallText(client, "props", Ref(snapshotId, counter, new() { ["filter"] = "Text" }))).Replace(" ", ""),
            StringComparison.Ordinal);
        Assert.Contains("degraded", await CallText(client, "styles", Ref(snapshotId, counter)),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("AccentBrush", await CallText(client, "resources", Ref(snapshotId, counter)),
            StringComparison.Ordinal);

        var action = await CallText(client, "action", Ref(snapshotId, increment, new()
        {
            ["pattern"] = "invoke", ["settleMs"] = 0,
        }));
        Assert.Contains("digest", action, StringComparison.Ordinal);

        var write = await CallText(client, "set-prop", Ref(snapshotId, counter, new()
        {
            ["owner"] = "TextBlock", ["name"] = "Text", ["value"] = "mcp-winui",
            ["settleMs"] = 0, ["snapshot"] = "targetSubtree",
        }));
        Assert.Contains("mcp-winui", write, StringComparison.Ordinal);
        Assert.Contains("snapshot", write, StringComparison.Ordinal);

        var pseudo = await client.CallToolAsync("pseudo-class", Ref(snapshotId, counter, new()
        {
            ["name"] = ":checked", ["on"] = true, ["settleMs"] = 0,
        }));
        Assert.True(pseudo.IsError == true);
        Assert.Contains("unsupported-capability", Text(pseudo), StringComparison.Ordinal);

        var routedInput = await client.CallToolAsync("input", new Dictionary<string, object?>
        {
            ["kind"] = "key", ["key"] = "Enter", ["mechanism"] = "routed", ["settleMs"] = 0,
        });
        Assert.True(routedInput.IsError == true);
        Assert.Contains("unsupported-capability", Text(routedInput), StringComparison.Ordinal);

        var shot = await client.CallToolAsync("screenshot");
        Assert.NotEqual(true, shot.IsError);
        var image = Assert.Single(shot.Content.OfType<ImageContentBlock>());
        Assert.Equal("image/png", image.MimeType);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4e, 0x47 }, image.DecodedData.ToArray()[..4]);

        var assets = await CallText(client, "assets");
        var assetUri = JsonDocument.Parse(assets).RootElement.GetProperty("assets").EnumerateArray()
            .Select(value => value.GetString()!)
            .Single(uri => uri.EndsWith("fixture.txt", StringComparison.Ordinal));
        var asset = await client.CallToolAsync("open-asset", new Dictionary<string, object?> { ["uri"] = assetUri });
        Assert.NotEqual(true, asset.IsError);
        Assert.Contains(asset.Content.OfType<TextContentBlock>(),
            block => block.Text.Contains("xamlmcp-winui-test-asset", StringComparison.Ordinal));
    }

    [WinUiDesktopFact]
    public async Task Real_Mcp_Client_Should_Send_Guarded_Raw_Input()
    {
        await using var host = await WinUiProcessFixture.StartAsync(connect: false, hidden: false);
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "xamlmcp-winui-raw-input-live",
            Command = "dotnet",
            Arguments = [WinUiProcessFixture.ServerOutputPath()],
            EnvironmentVariables = new Dictionary<string, string?>
            {
                ["XAML_MCP_DIR"] = host.DiscoveryDirectory,
            },
        });
        await using var client = await McpClient.CreateAsync(transport);
        await CallText(client, "attach", new() { ["pid"] = host.Process.Id });

        var tree = JsonDocument.Parse(await CallText(client, "tree")).RootElement.Clone();
        var snapshotId = tree.GetProperty("snapshotId").GetInt64();
        var increment = RequireNodeId(tree, "incrementButton");

        var input = await CallText(client, "input", Ref(snapshotId, increment, new()
        {
            ["kind"] = "click",
            ["settleMs"] = 0,
        }));

        Assert.Contains("\"mechanism\":\"raw\"", input.Replace(" ", ""), StringComparison.Ordinal);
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
        arguments["target"] = new { snapshotId, nodeId };
        return arguments;
    }

    private static int RequireNodeId(JsonElement tree, string name)
        => TryNodeId(tree, name) ?? throw new InvalidOperationException($"Node '{name}' was not found.");

    private static int? TryNodeId(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("name", out var nodeName) && nodeName.GetString() == name
                && element.TryGetProperty("nodeId", out var nodeId)) return nodeId.GetInt32();
            foreach (var property in element.EnumerateObject())
            {
                if (TryNodeId(property.Value, name) is { } found) return found;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in element.EnumerateArray())
            {
                if (TryNodeId(child, name) is { } found) return found;
            }
        }
        return null;
    }
}
