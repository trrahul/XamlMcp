using System.Text;
using System.Text.Json;
using Xunit;

namespace XamlMcp.WinUI.Tests.Live;

[Collection(LiveWinUiCollection.Name)]
public sealed class LiveWinUiAgentTests
{
    [Fact]
    public async Task Real_Unpackaged_Process_Should_Authenticate_Reconnect_And_Cleanup()
    {
        var host = await WinUiProcessFixture.StartAsync(connect: false);
        var directory = host.DiscoveryDirectory;
        try
        {
            Assert.Equal("winui", host.Instance.FrameworkId);
            Assert.Contains("WinUI", host.Instance.MainWindowTitle, StringComparison.Ordinal);
            var error = await host.ConnectExpectingAuthenticationErrorAsync("wrong-token");
            Assert.Contains("unauthenticated", error.ToString(), StringComparison.Ordinal);
            await host.ConnectAsync();
            Assert.Equal("winui", (await host.CallResultAsync("getCapabilities"))
                .GetProperty("frameworkId").GetString());
            await host.ReconnectAsync();
            Assert.NotEmpty((await host.CallResultAsync("getTree")).GetProperty("roots").EnumerateArray());
        }
        finally
        {
            await host.DisposeAsync();
        }
        Assert.False(Directory.Exists(directory));
    }

    [Fact]
    public async Task Real_Unpackaged_Process_Should_Exercise_Every_Enabled_Surface()
    {
        await using var host = await WinUiProcessFixture.StartAsync();
        var capabilities = await host.CallResultAsync("getCapabilities");
        var tools = capabilities.GetProperty("tools");
        foreach (var name in new[]
                 {
                     "tree", "search", "ancestors", "props", "set-prop", "styles", "resources",
                     "screenshot", "input", "input-raw", "action", "assets", "open-asset",
                     "observe", "action.command",
                 })
        {
            Assert.True(tools.GetProperty(name).GetBoolean(), name);
        }
        foreach (var name in new[]
                 {
                     "tree.logical", "props.complete", "pseudo-class", "input-routed",
                     "search.styleClass", "search.pseudoClass",
                 })
        {
            Assert.False(tools.GetProperty(name).GetBoolean(), name);
        }

        var tree = await host.CallResultAsync("getTree", new { scope = "visual" });
        var snapshotId = tree.GetProperty("snapshotId").GetInt64();
        var counter = RequireNodeId(tree, "counterText");
        var increment = RequireNodeId(tree, "incrementButton");
        var toggle = RequireNodeId(tree, "toggleCheck");
        var slider = RequireNodeId(tree, "rangeSlider");
        var combo = RequireNodeId(tree, "detailsCombo");
        var selection = RequireNodeId(tree, "choiceBeta");
        var command = RequireNodeId(tree, "commandButton");
        var input = RequireNodeId(tree, "inputText");
        var scroll = RequireNodeId(tree, "rootScroll");

        var search = await host.CallResultAsync("search", new { name = "counterText" });
        Assert.Contains(search.GetProperty("matches").EnumerateArray(),
            match => match.GetProperty("name").GetString() == "counterText");
        tree = await host.CallResultAsync("getTree", new { scope = "visual" });
        snapshotId = tree.GetProperty("snapshotId").GetInt64();
        counter = RequireNodeId(tree, "counterText");
        increment = RequireNodeId(tree, "incrementButton");
        toggle = RequireNodeId(tree, "toggleCheck");
        slider = RequireNodeId(tree, "rangeSlider");
        combo = RequireNodeId(tree, "detailsCombo");
        selection = RequireNodeId(tree, "choiceBeta");
        command = RequireNodeId(tree, "commandButton");
        input = RequireNodeId(tree, "inputText");
        scroll = RequireNodeId(tree, "rootScroll");

        Assert.NotEmpty((await host.CallResultAsync(
            "getAncestors", new { target = new { snapshotId, nodeId = counter } })).GetProperty("ancestors").EnumerateArray());
        Assert.Contains((await host.CallResultAsync("getProps", new
        {
            target = new { snapshotId, nodeId = counter }, filter = "Text",
        })).GetProperty("properties").EnumerateArray(), row => row.GetProperty("name").GetString() == "Text");
        Assert.True((await host.CallResultAsync(
            "getStyles", new { target = new { snapshotId, nodeId = counter } })).GetProperty("degraded").GetBoolean());
        Assert.Contains((await host.CallResultAsync("getResources", new
        {
            target = new { snapshotId, nodeId = counter },
        })).GetProperty("resources").EnumerateArray(), row => row.GetProperty("key").GetString() == "AccentBrush");

        var shot = await host.CallResultAsync("screenshot");
        Assert.Equal("png", shot.GetProperty("format").GetString());
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4e, 0x47 }, shot.GetProperty("data").GetBytesFromBase64()[..4]);

        foreach (var (nodeId, pattern, args) in new[]
                 {
                     (increment, "invoke", (string?)null),
                     (toggle, "toggle", null),
                     (input, "value", "live-value"),
                     (slider, "rangeValue", "60"),
                     (combo, "expand", null),
                     (combo, "collapse", null),
                     (selection, "select", null),
                     (selection, "removeFromSelection", null),
                     (selection, "addToSelection", null),
                     (command, "command", null),
                 })
        {
            var action = await host.CallResultAsync("invokeAction", new
            {
                target = new { snapshotId, nodeId },
                pattern,
                args = args is null ? null : new { kind = "string", text = args },
                observe = new { settleMs = 0 },
            });
            Assert.Equal(pattern, action.GetProperty("pattern").GetString());
            Assert.True(action.TryGetProperty("digest", out _));
        }

        var scrolled = await host.CallResultAsync("invokeAction", new
        {
            target = new { snapshotId, nodeId = scroll }, pattern = "scroll",
            scrollVertical = 75d, observe = new { settleMs = 0 },
        });
        Assert.Equal("scroll", scrolled.GetProperty("pattern").GetString());

        var written = await host.CallResultAsync("setProp", new
        {
            target = new { snapshotId, nodeId = counter }, owner = "TextBlock", name = "Text",
            value = new { kind = "string", text = "observed-winui" },
            observe = new { settleMs = 0, snapshot = "targetSubtree" },
        });
        Assert.Equal("observed-winui", written.GetProperty("effectiveValue").GetProperty("text").GetString());
        Assert.True(written.TryGetProperty("digest", out _));
        Assert.True(written.GetProperty("snapshot").GetProperty("tree")
            .GetProperty("snapshotId").GetInt64() > snapshotId);
        var retained = await host.CallResultAsync("getProps", new
        {
            target = new { snapshotId, nodeId = counter },
        });
        Assert.NotEmpty(retained.GetProperty("properties").EnumerateArray());

        foreach (var (method, parameters) in new (string, object)[]
                 {
                     ("pseudoClass", new { }),
                     ("input", new { }),
                     ("search", new { styleClass = "fixture" }),
                     ("search", new { pseudoClass = ":checked" }),
                     ("getTree", new { scope = "logical" }),
                 })
        {
            Assert.Contains("unsupported-capability",
                (await host.CallErrorAsync(method, parameters)).ToString(), StringComparison.Ordinal);
        }

        var assets = await host.CallResultAsync("getAssets");
        var fixture = Assert.Single(
            assets.GetProperty("assets").EnumerateArray().Select(value => value.GetString()!),
            uri => uri.EndsWith("fixture.txt", StringComparison.Ordinal));
        var asset = await host.CallResultAsync("openAsset", new { uri = fixture });
        Assert.Equal("text/plain", asset.GetProperty("contentType").GetString());
        Assert.Equal("xamlmcp-winui-test-asset",
            Encoding.UTF8.GetString(asset.GetProperty("data").GetBytesFromBase64()).TrimEnd('\r', '\n'));
    }

    private static int RequireNodeId(JsonElement element, string name)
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
