using System.Text;
using System.Text.Json;
using Xunit;

namespace XamlMcp.Wpf.Tests.Live;

public sealed class LiveWpfAgentTests
{
    [Fact]
    public async Task Real_Wpf_Process_Should_Exercise_The_Agent_Surface_And_Proof_Gates()
    {
        await using var host = await WpfProcessFixture.StartAsync();

        var capabilities = await host.CallResultAsync("getCapabilities");
        Assert.Equal("wpf", capabilities.GetProperty("frameworkId").GetString());
        var tools = capabilities.GetProperty("tools");
        foreach (var name in new[] { "tree", "search", "ancestors", "props", "set-prop", "styles",
                     "resources", "screenshot", "input", "input-routed", "action", "assets", "open-asset", "observe" })
        {
            Assert.True(tools.GetProperty(name).GetBoolean(), name);
        }
        Assert.False(tools.GetProperty("pseudo-class").GetBoolean());
        Assert.False(tools.GetProperty("input-raw").GetBoolean());

        var search = await host.CallResultAsync("search", new { name = "counterText" });
        Assert.Equal(1, search.GetProperty("matches").GetArrayLength());

        var tree = await host.CallResultAsync("getTree", new { scope = "visual" });
        var snapshotId = tree.GetProperty("snapshotId").GetInt64();
        var counter = RequireNodeId(tree, "counterText");
        var toggle = RequireNodeId(tree, "toggleCheck");
        var input = RequireNodeId(tree, "inputText");
        var increment = RequireNodeId(tree, "incrementButton");
        var slider = RequireNodeId(tree, "rangeSlider");
        var expander = RequireNodeId(tree, "detailsExpander");
        var selection = RequireNodeId(tree, "selectionRadio");
        var scroll = RequireNodeId(tree, "rootScroll");
        var command = RequireNodeId(tree, "commandButton");

        var ancestors = await host.CallResultAsync("getAncestors", new { target = new { snapshotId, nodeId = counter } });
        Assert.NotEmpty(ancestors.GetProperty("ancestors").EnumerateArray());
        var props = await host.CallResultAsync("getProps", new
        {
            target = new { snapshotId, nodeId = counter }, filter = "Text",
        });
        Assert.Contains(props.GetProperty("properties").EnumerateArray(),
            row => row.GetProperty("name").GetString() == "Text");
        var styles = await host.CallResultAsync("getStyles", new { target = new { snapshotId, nodeId = counter } });
        Assert.True(styles.TryGetProperty("frames", out _));
        var resources = await host.CallResultAsync("getResources", new { target = new { snapshotId, nodeId = counter } });
        Assert.Contains(resources.GetProperty("resources").EnumerateArray(),
            row => row.GetProperty("key").GetString() == "AccentBrush");

        var shot = await host.CallResultAsync("screenshot", new { });
        Assert.Equal("png", shot.GetProperty("format").GetString());
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4e, 0x47 }, shot.GetProperty("data").GetBytesFromBase64()[..4]);

        var typed = await host.CallResultAsync("input", new
        {
            target = new { snapshotId, nodeId = input }, kind = "type", text = "live-wpf",
            observe = new { settleMs = 0 },
        });
        Assert.Equal("routed", typed.GetProperty("mechanism").GetString());
        var toggled = await host.CallResultAsync("invokeAction", new
        {
            target = new { snapshotId, nodeId = toggle }, pattern = "toggle",
            observe = new { settleMs = 0 },
        });
        Assert.Equal("toggle", toggled.GetProperty("pattern").GetString());
        foreach (var (nodeId, pattern, args, horizontal, vertical) in new[]
                 {
                     (increment, "invoke", (string?)null, (double?)null, (double?)null),
                     (input, "value", "action-value", null, null),
                     (slider, "rangeValue", "60", null, null),
                     (expander, "expand", null, null, null),
                     (expander, "collapse", null, null, null),
                     (selection, "select", null, null, null),
                     (selection, "addToSelection", null, null, null),
                     (scroll, "scroll", null, null, 50),
                     (command, "command", null, null, null),
                 })
        {
            var action = await host.CallResultAsync("invokeAction", new
            {
                target = new { snapshotId, nodeId },
                pattern,
                args = args is null ? null : new { kind = "string", text = args },
                scrollHorizontal = horizontal,
                scrollVertical = vertical,
                observe = new { settleMs = 0 },
            });
            Assert.Equal(pattern, action.GetProperty("pattern").GetString());
        }
        await host.CallResultAsync("setProp", new
        {
            target = new { snapshotId, nodeId = selection }, owner = "ToggleButton", name = "IsChecked",
            value = new { kind = "boolean", text = "false" }, observe = new { enabled = false },
        });
        var removed = await host.CallResultAsync("invokeAction", new
        {
            target = new { snapshotId, nodeId = selection }, pattern = "removeFromSelection",
            observe = new { settleMs = 0 },
        });
        Assert.Equal("removeFromSelection", removed.GetProperty("pattern").GetString());

        var written = await host.CallResultAsync("setProp", new
        {
            target = new { snapshotId, nodeId = counter }, owner = "TextBlock", name = "Text",
            value = new { kind = "string", text = "observed-wpf" },
            observe = new { settleMs = 0, snapshot = "targetSubtree" },
        });
        Assert.Equal("observed-wpf", written.GetProperty("effectiveValue").GetProperty("text").GetString());
        Assert.True(written.TryGetProperty("digest", out _));
        Assert.True(written.TryGetProperty("snapshot", out var fresh));
        Assert.True(fresh.GetProperty("tree").GetProperty("snapshotId").GetInt64() > snapshotId);

        var retained = await host.CallResultAsync("getProps", new
        {
            target = new { snapshotId, nodeId = counter }, filter = "Text",
        });
        Assert.NotEmpty(retained.GetProperty("properties").EnumerateArray());
        var pseudo = await host.CallErrorAsync("pseudoClass", new { });
        Assert.Contains("unsupported-capability", pseudo.ToString(), StringComparison.Ordinal);
        var styleSearch = await host.CallErrorAsync("search", new { styleClass = "fixture" });
        Assert.Contains("unsupported-capability", styleSearch.ToString(), StringComparison.Ordinal);
        var raw = await host.CallErrorAsync("input", new { kind = "move", mechanism = "raw", x = 1, y = 1 });
        Assert.Contains("unsupported-capability", raw.ToString(), StringComparison.Ordinal);

        var assets = await host.CallResultAsync("getAssets", new { });
        var fixture = Assert.Single(
            assets.GetProperty("assets").EnumerateArray().Select(value => value.GetString()!),
            uri => uri.EndsWith("assets/fixture.txt", StringComparison.Ordinal));
        var asset = await host.CallResultAsync("openAsset", new { uri = fixture });
        Assert.Equal("text/plain", asset.GetProperty("contentType").GetString());
        var assetText = Encoding.UTF8.GetString(asset.GetProperty("data").GetBytesFromBase64());
        Assert.Equal("xamlmcp-wpf-test-asset", assetText.TrimEnd('\r', '\n'));
    }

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
