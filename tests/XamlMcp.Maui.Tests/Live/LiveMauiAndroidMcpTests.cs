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
        Assert.DoesNotContain(tools, tool => tool.Name is "window-list" or "dialog-list");

        var appsText = await CallText(client, "list-apps");
        Assert.DoesNotContain(fixture.Descriptor.Token, appsText, StringComparison.Ordinal);
        var app = Assert.Single(JsonDocument.Parse(appsText).RootElement
            .GetProperty("apps").EnumerateArray());
        Assert.Equal("android", app.GetProperty("platform").GetString());
        Assert.Equal(AndroidAdbFixture.PackageId, app.GetProperty("package").GetString());
        var instanceId = app.GetProperty("instanceId").GetString()!;

        var attached = await CallText(
            client, "attach", new() { ["instanceId"] = instanceId });
        Assert.Contains("\"frameworkId\":\"maui\"", attached.Replace(" ", ""),
            StringComparison.Ordinal);

        var tree = JsonDocument.Parse(await CallText(
            client, "tree", new() { ["scope"] = "logical" })).RootElement.Clone();
        var snapshot = tree.GetProperty("snapshotId").GetInt64();
        var entry = LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "nameEntry");
        var button = LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "runButton");

        Assert.Contains("nameEntry", await CallText(
            client, "search", new() { ["name"] = "nameEntry" }), StringComparison.Ordinal);
        tree = JsonDocument.Parse(await CallText(
            client, "tree", new() { ["scope"] = "logical" })).RootElement.Clone();
        snapshot = tree.GetProperty("snapshotId").GetInt64();
        entry = LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "nameEntry");
        button = LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "runButton");
        Assert.Contains("Text", await CallText(
            client, "props", Ref(snapshot, entry, new() { ["filter"] = "Text" })),
            StringComparison.Ordinal);
        Assert.Contains("invoke", await CallText(client, "action", Ref(snapshot, button, new()
        {
            ["pattern"] = "invoke",
            ["observe"] = false,
        })), StringComparison.Ordinal);

        var screenshot = await client.CallToolAsync("screenshot");
        Assert.False(screenshot.IsError == true, Text(screenshot));
        var image = Assert.Single(screenshot.Content.OfType<ImageContentBlock>());
        Assert.Equal("image/png", image.MimeType);

        var assets = JsonDocument.Parse(await CallText(client, "assets")).RootElement;
        var assetUri = Assert.Single(assets.GetProperty("assets").EnumerateArray()
            .Select(value => value.GetString()!), value =>
                value.EndsWith("xamlmcp-fixture.txt", StringComparison.Ordinal));
        Assert.Contains("Android packaged asset fixture", await CallText(
            client, "open-asset", new() { ["uri"] = assetUri }), StringComparison.Ordinal);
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

    private static Dictionary<string, object?> Ref(
        long snapshot,
        int node,
        Dictionary<string, object?>? rest = null)
    {
        var arguments = rest ?? new Dictionary<string, object?>();
        arguments["snapshotId"] = snapshot;
        arguments["nodeId"] = node;
        return arguments;
    }
}
