using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using XamlMcp.Tests.Shared;
using Xunit;

namespace XamlMcp.Wpf.Tests.Live;

public sealed class LiveWpfMcpTests
{
    private static IReadOnlyList<string> ExpectedTools => McpToolSurface.Names;

    [Fact]
    public async Task Real_Mcp_Client_Should_Drive_Every_Wpf_Tool()
    {
        await using var host = await WpfProcessFixture.StartAsync(connect: false);
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "xamlmcp-wpf-live",
            Command = "dotnet",
            Arguments = [WpfProcessFixture.ServerOutputPath()],
            EnvironmentVariables = new Dictionary<string, string?>
            {
                ["XAML_MCP_DIR"] = host.DiscoveryDirectory,
            },
        });
        await using var client = await McpClient.CreateAsync(transport);

        var tools = await client.ListToolsAsync();
        Assert.Equal(
            ExpectedTools.Order(StringComparer.Ordinal),
            tools.Select(tool => tool.Name).Order(StringComparer.Ordinal));

        var apps = await CallText(client, "list-apps");
        Assert.Contains($"\"pid\":{host.Process.Id}", apps.Replace(" ", ""), StringComparison.Ordinal);
        Assert.DoesNotContain(host.Instance.Token, apps, StringComparison.Ordinal);
        Assert.DoesNotContain(host.Instance.PipeName, apps, StringComparison.Ordinal);

        var attach = await CallText(client, "attach", new() { ["pid"] = host.Process.Id });
        Assert.Contains("\"frameworkId\":\"wpf\"", attach.Replace(" ", ""), StringComparison.Ordinal);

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
        var input = RequireNodeId(tree, "inputText");
        var toggle = RequireNodeId(tree, "toggleCheck");

        var search = await CallText(client, "search", new() { ["name"] = "counterText" });
        Assert.Contains("counterText", search, StringComparison.Ordinal);
        tree = JsonDocument.Parse(await CallText(client, "tree")).RootElement.Clone();
        snapshotId = tree.GetProperty("snapshotId").GetInt64();
        counter = RequireNodeId(tree, "counterText");
        input = RequireNodeId(tree, "inputText");
        toggle = RequireNodeId(tree, "toggleCheck");
        var bindingHealthy = RequireNodeId(tree, "bindingHealthy");
        var bindingMissingSource = RequireNodeId(tree, "bindingMissingSource");
        var bindingWrongPath = RequireNodeId(tree, "bindingWrongPath");
        var bindingConverterFailure = RequireNodeId(tree, "bindingConverterFailure");
        var failureTrigger = RequireNodeId(tree, "failureTrigger");

        Assert.Contains("Window", await CallText(client, "ancestors", Ref(snapshotId, counter)),
            StringComparison.Ordinal);
        Assert.Contains("\"name\":\"Text\"",
            (await CallText(client, "props", Ref(snapshotId, counter, new() { ["filter"] = "Text" }))).Replace(" ", ""),
            StringComparison.Ordinal);
        Assert.Contains("frames", await CallText(client, "styles", Ref(snapshotId, counter)),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("AccentBrush", await CallText(client, "resources", Ref(snapshotId, counter)),
            StringComparison.Ordinal);
        Assert.Contains("\"status\":\"active\"", (await CallText(
            client, "bindings", Ref(snapshotId, bindingHealthy))).Replace(" ", ""));
        Assert.Contains("missing-source", await CallText(
            client, "bindings", Ref(snapshotId, bindingMissingSource)));
        Assert.Contains("path-error", await CallText(
            client, "bindings", Ref(snapshotId, bindingWrongPath)));
        Assert.Contains("converter-error", await CallText(
            client, "bindings", Ref(snapshotId, bindingConverterFailure)));

        var failureAction = JsonDocument.Parse(await CallText(client, "action",
            Ref(snapshotId, failureTrigger, new() { ["pattern"] = "invoke" }))).RootElement;
        var failureCursor = failureAction.GetProperty("failureCursor");
        var failures = await CallText(client, "failures", new()
        {
            ["cursor"] = new
            {
                scope = failureCursor.GetProperty("scope").GetString(),
                version = failureCursor.GetProperty("version").GetInt64(),
            },
        });
        var failureEntries = JsonDocument.Parse(failures).RootElement.GetProperty("entries").EnumerateArray().ToArray();
        Assert.NotEmpty(failureEntries);
        Assert.Contains(failureEntries, entry => entry.GetProperty("category").GetString() == "path-error");

        await CallText(client, "input", Ref(snapshotId, input, new()
        {
            ["kind"] = "type", ["text"] = "mcp-wpf", ["settleMs"] = 0,
        }));
        await CallText(client, "action", Ref(snapshotId, toggle, new()
        {
            ["pattern"] = "toggle", ["settleMs"] = 0,
        }));
        await CallText(client, "set-prop", Ref(snapshotId, counter, new()
        {
            ["owner"] = "TextBlock", ["name"] = "Text", ["value"] = "mcp-wpf",
            ["settleMs"] = 0,
        }));
        Assert.Contains("mcp-wpf", await CallText(client, "props",
            Ref(snapshotId, counter, new() { ["filter"] = "Text" })), StringComparison.Ordinal);

        var pseudo = await client.CallToolAsync("pseudo-class", Ref(snapshotId, toggle, new()
        {
            ["name"] = ":checked", ["on"] = true, ["settleMs"] = 0,
        }));
        Assert.True(pseudo.IsError == true);
        Assert.Contains("unsupported-capability", Text(pseudo), StringComparison.Ordinal);

        var shot = await client.CallToolAsync("screenshot");
        Assert.NotEqual(true, shot.IsError);
        var image = Assert.Single(shot.Content.OfType<ImageContentBlock>());
        Assert.Equal("image/png", image.MimeType);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4e, 0x47 }, image.DecodedData.ToArray()[..4]);
        Assert.Contains(shot.Content.OfType<TextContentBlock>(), block => block.Text.Contains("pixelWidth", StringComparison.Ordinal));

        var assets = await CallText(client, "assets");
        var assetUri = JsonDocument.Parse(assets).RootElement.GetProperty("assets").EnumerateArray()
            .Select(value => value.GetString()!)
            .Single(uri => uri.EndsWith("assets/fixture.txt", StringComparison.Ordinal));
        var asset = await client.CallToolAsync("open-asset", new Dictionary<string, object?> { ["uri"] = assetUri });
        Assert.NotEqual(true, asset.IsError);
        Assert.Contains(asset.Content.OfType<TextContentBlock>(),
            block => block.Text.Contains("xamlmcp-wpf-test-asset", StringComparison.Ordinal));
        Assert.Contains(asset.Content.OfType<TextContentBlock>(),
            block => block.Text.Contains("contentType", StringComparison.Ordinal));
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
