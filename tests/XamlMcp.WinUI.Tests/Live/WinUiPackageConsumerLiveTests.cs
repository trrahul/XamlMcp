using System.Text;
using System.Text.Json;
using Xunit;

namespace XamlMcp.WinUI.Tests.Live;

[Collection(LiveWinUiCollection.Name)]
public sealed class WinUiPackageConsumerLiveTests
{
    [WinUiConsumerFact]
    public async Task Published_Package_Consumer_Should_Attach_Act_And_Read_Assets()
    {
        var executable = Environment.GetEnvironmentVariable("XAMLMCP_WINUI_CONSUMER_EXE")!;
        Assert.True(Path.IsPathFullyQualified(executable));
        Assert.True(File.Exists(executable));

        await using var host = await WinUiProcessFixture.StartAsync(hostPath: executable);
        Assert.Equal("winui", (await host.CallResultAsync("getCapabilities"))
            .GetProperty("frameworkId").GetString());

        var tree = await host.CallResultAsync("getTree", new { scope = "visual" });
        var snapshotId = tree.GetProperty("snapshotId").GetInt64();
        var button = RequireNodeId(tree, "consumerButton");
        var action = await host.CallResultAsync("invokeAction", new
        {
            @ref = new { snapshotId, nodeId = button }, pattern = "invoke",
            observe = new { settleMs = 0 },
        });
        Assert.Equal("invoke", action.GetProperty("pattern").GetString());

        var assets = await host.CallResultAsync("getAssets");
        var fixture = Assert.Single(
            assets.GetProperty("assets").EnumerateArray().Select(value => value.GetString()!),
            uri => uri.EndsWith("fixture.txt", StringComparison.Ordinal));
        var asset = await host.CallResultAsync("openAsset", new { uri = fixture });
        Assert.Equal("xamlmcp-winui-consumer-asset",
            Encoding.UTF8.GetString(asset.GetProperty("data").GetBytesFromBase64()).TrimEnd('\r', '\n'));
    }

    private static int RequireNodeId(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("name", out var nodeName) && nodeName.GetString() == name
                && element.TryGetProperty("nodeId", out var nodeId)) return nodeId.GetInt32();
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
