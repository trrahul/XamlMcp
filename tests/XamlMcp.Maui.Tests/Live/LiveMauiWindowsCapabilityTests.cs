using System.Text;
using System.Text.Json;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Maui.Tests.Live;

[Collection(MauiLiveCollection.Name)]
public sealed class LiveMauiWindowsCapabilityTests
{
    [MauiDesktopFact]
    public async Task Windows_Agent_Should_Reject_Wrong_Tokens_And_Accept_Reconnects()
    {
        await using var host = await MauiProcessFixture.StartAsync(connect: false);
        var wrong = await host.AuthenticateSeparatelyAsync("wrong-token");
        Assert.Equal("unauthenticated",
            wrong.GetProperty("error").GetProperty("data").GetProperty("code").GetString());

        await host.ConnectAsync();
        Assert.Equal("maui", (await host.CallResultAsync("getCapabilities"))
            .GetProperty("frameworkId").GetString());
        await host.DisconnectAsync();
        await host.ConnectAsync();
        Assert.Equal("maui", (await host.CallResultAsync("getCapabilities"))
            .GetProperty("frameworkId").GetString());
    }

    [MauiDesktopFact]
    public async Task Windows_Agent_Should_Exercise_All_Advertised_Routes_And_Typed_Rejections()
    {
        await using var host = await MauiProcessFixture.StartAsync();
        var capabilities = await host.CallResultAsync("getCapabilities");
        var tools = capabilities.GetProperty("tools");
        foreach (var capability in new[]
        {
            "tree", "search", "ancestors", "props", "set-prop", "styles", "resources",
            "screenshot", "input", "input-raw", "action", "action.command", "assets",
            "open-asset", "observe", "search.styleClass",
        })
        {
            Assert.True(tools.GetProperty(capability).GetBoolean(), capability);
        }
        foreach (var capability in new[] { "input-routed", "pseudo-class", "search.pseudoClass", "props.complete" })
        {
            Assert.False(tools.GetProperty(capability).GetBoolean(), capability);
        }

        var styleSearch = await host.CallResultAsync("search",
            new SearchRequest { StyleClass = "fixtureClass" });
        Assert.Single(styleSearch.GetProperty("matches").EnumerateArray());
        var tree = await host.CallResultAsync("getTree", new TreeRequest { Scope = "logical" });
        var snapshot = tree.GetProperty("snapshotId").GetInt64();
        var status = Target(snapshot, LiveMauiAgentTests.RequireNodeId(tree, "statusLabel"));
        var entry = Target(snapshot, LiveMauiAgentTests.RequireNodeId(tree, "nameEntry"));
        var toggle = Target(snapshot, LiveMauiAgentTests.RequireNodeId(tree, "toggleCheck"));
        var slider = Target(snapshot, LiveMauiAgentTests.RequireNodeId(tree, "rangeSlider"));
        var picker = Target(snapshot, LiveMauiAgentTests.RequireNodeId(tree, "expandPicker"));
        var scroll = Target(snapshot, LiveMauiAgentTests.RequireNodeId(tree, "fixtureScroll"));
        var mutation = Target(snapshot, LiveMauiAgentTests.RequireNodeId(tree, "mutationButton"));
        var marker = Target(snapshot, LiveMauiAgentTests.RequireNodeId(tree, "renderMarker"));

        var ancestors = await host.CallResultAsync("getAncestors", new TargetRequest { Target = entry });
        Assert.NotEmpty(ancestors.GetProperty("ancestors").EnumerateArray());
        var styles = await host.CallResultAsync("getStyles", new TargetRequest { Target = status });
        Assert.True(styles.GetProperty("degraded").GetBoolean());
        Assert.Contains(styles.GetProperty("frames").EnumerateArray(), frame =>
            frame.GetProperty("frameType").GetString() == "Style");
        Assert.Contains(styles.GetProperty("frames").EnumerateArray(), frame =>
            frame.GetProperty("frameType").GetString() == "StyleClass");
        Assert.Contains(styles.GetProperty("frames").EnumerateArray(), frame =>
            frame.GetProperty("frameType").GetString() == "VisualState");

        var rootImage = await host.CallResultAsync("screenshot", new ScreenshotRequest());
        var nodeImage = await host.CallResultAsync("screenshot", new ScreenshotRequest { Target = marker });
        Assert.True(rootImage.GetProperty("pixelWidth").GetInt32() > 0);
        Assert.True(nodeImage.GetProperty("pixelWidth").GetInt32() > 0);
        Assert.NotEmpty(nodeImage.GetProperty("data").GetBytesFromBase64());

        await host.CallResultAsync("invokeAction", new ActionRequest
        {
            Target = toggle,
            Pattern = "toggle",
            Observe = new ObserveOptionsDto { Enabled = false },
        });
        Assert.Equal("true", PropertyText(await Props(host, toggle, "IsChecked"), "IsChecked"),
            ignoreCase: true);
        await host.CallResultAsync("invokeAction", new ActionRequest
        {
            Target = slider,
            Pattern = "rangeValue",
            Args = new ValueDto(ValueKind.String, "7", null, null, false),
            Observe = new ObserveOptionsDto { Enabled = false },
        });
        Assert.Equal("7", PropertyText(await Props(host, slider, "Value"), "Value"));
        await host.CallResultAsync("invokeAction", new ActionRequest
        {
            Target = picker,
            Pattern = "expand",
            Observe = new ObserveOptionsDto { Enabled = false },
        });
        await host.CallResultAsync("invokeAction", new ActionRequest
        {
            Target = picker,
            Pattern = "collapse",
            Observe = new ObserveOptionsDto { Enabled = false },
        });
        await host.CallResultAsync("invokeAction", new ActionRequest
        {
            Target = scroll,
            Pattern = "scroll",
            ScrollVertical = 50,
            Observe = new ObserveOptionsDto { Enabled = false },
        });

        var observed = await host.CallResultAsync("invokeAction", new ActionRequest
        {
            Target = mutation,
            Pattern = "command",
            Observe = new ObserveOptionsDto { SettleMs = 0, Snapshot = "window" },
        });
        Assert.True(observed.GetProperty("digest").GetProperty("nodesAddedTotal").GetInt32() > 0);
        Assert.Equal("dynamicChild", FindName(observed.GetProperty("snapshot")));

        var assets = await host.CallResultAsync("getAssets");
        var assetUri = Assert.Single(assets.GetProperty("assets").EnumerateArray()
            .Select(value => value.GetString()!), value =>
                value.EndsWith("xamlmcp-fixture.txt", StringComparison.Ordinal));
        var asset = await host.CallResultAsync("openAsset", new OpenAssetRequest { Uri = assetUri });
        Assert.Equal("XamlMcp MAUI packaged asset fixture.",
            Encoding.UTF8.GetString(asset.GetProperty("data").GetBytesFromBase64()).Trim());

        await AssertError(host, "pseudoClass", new { }, "unsupported-capability");
        await AssertError(host, "getTree", new TreeRequest { Scope = "native" },
            "unsupported-capability");
        await AssertError(host, "search", new SearchRequest { PseudoClass = ":pressed" },
            "unsupported-capability");
        var currentTree = await host.CallResultAsync(
            "getTree", new TreeRequest { Scope = "logical" });
        var currentEntry = Target(
            currentTree.GetProperty("snapshotId").GetInt64(),
            LiveMauiAgentTests.RequireNodeId(currentTree, "nameEntry"));
        await AssertError(host, "input", new InputRequest
        {
            Target = currentEntry,
            Kind = "click",
            Mechanism = "routed",
            Observe = new ObserveOptionsDto { Enabled = false },
        }, "unsupported-capability");
    }

    private static TargetDto Target(long snapshot, int node)
        => new() { SnapshotId = snapshot, NodeId = node };

    private static Task<JsonElement> Props(
        MauiProcessFixture host,
        TargetDto target,
        string filter)
        => host.CallResultAsync("getProps", new PropsRequest { Target = target, Filter = filter });

    private static string? PropertyText(JsonElement props, string name)
        => props.GetProperty("properties").EnumerateArray()
            .Single(row => row.GetProperty("name").GetString() == name)
            .GetProperty("value").GetProperty("text").GetString();

    private static string? FindName(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            if (value.TryGetProperty("name", out var name) && name.GetString() == "dynamicChild")
            { return name.GetString(); }
            foreach (var property in value.EnumerateObject())
            {
                if (FindName(property.Value) is { } found) { return found; }
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in value.EnumerateArray())
            {
                if (FindName(child) is { } found) { return found; }
            }
        }
        return null;
    }

    private static async Task AssertError(
        MauiProcessFixture host,
        string method,
        object parameters,
        string code)
    {
        var error = await host.CallErrorAsync(method, parameters);
        Assert.Contains(code, error.ToString(), StringComparison.Ordinal);
    }
}
