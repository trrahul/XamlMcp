using System.Text;
using System.Text.Json;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Maui.Tests.Live;

[Collection(AndroidLiveCollection.Name)]
public sealed class LiveMauiAndroidCapabilityTests(AndroidAdbFixture fixture)
{
    [AndroidLiveFact]
    public async Task Emulator_Should_Exercise_Android_Capabilities_And_Typed_Rejections()
    {
        await fixture.ConnectAsync();
        try
        {
            var capabilities = await fixture.CallResultAsync("getCapabilities");
            var tools = capabilities.GetProperty("tools");
            foreach (var capability in new[]
            {
                "tree", "search", "ancestors", "props", "set-prop", "styles", "resources",
                "screenshot", "input", "action", "assets", "open-asset", "observe",
                "search.styleClass",
            })
            {
                Assert.True(tools.GetProperty(capability).GetBoolean(), capability);
            }
            foreach (var capability in new[]
            {
                "input-raw", "pseudo-class", "search.pseudoClass", "props.complete",
            })
            {
                Assert.False(tools.GetProperty(capability).GetBoolean(), capability);
            }

            Assert.Single((await fixture.CallResultAsync(
                "search", new SearchRequest { Name = "nameEntry" }))
                .GetProperty("matches").EnumerateArray());
            var tree = await fixture.CallResultAsync(
                "getTree", new TreeRequest { Scope = "logical" });
            var snapshot = tree.GetProperty("snapshotId").GetInt64();
            var status = Ref(snapshot, RequireNodeId(tree, "statusLabel"));
            var entry = Ref(snapshot, RequireNodeId(tree, "nameEntry"));
            var button = Ref(snapshot, RequireNodeId(tree, "runButton"));
            var slider = Ref(snapshot, RequireNodeId(tree, "rangeSlider"));
            var marker = Ref(snapshot, RequireNodeId(tree, "renderMarker"));

            Assert.NotEmpty((await fixture.CallResultAsync("getAncestors", entry))
                .GetProperty("ancestors").EnumerateArray());
            Assert.True((await fixture.CallResultAsync("getStyles", status))
                .GetProperty("degraded").GetBoolean());

            var rootImage = await fixture.CallResultAsync("screenshot", new ScreenshotRequest());
            var nodeImage = await fixture.CallResultAsync(
                "screenshot", new ScreenshotRequest { Ref = marker });
            AssertPng(rootImage);
            AssertPng(nodeImage);

            await fixture.CallResultAsync("invokeAction", new ActionRequest
            {
                Ref = button,
                Pattern = "invoke",
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("Ran: from-android", await PropertyText(status, "Text"));

            await fixture.CallResultAsync("invokeAction", new ActionRequest
            {
                Ref = slider,
                Pattern = "rangeValue",
                Args = new ValueDto(ValueKind.String, "7", null, null, false),
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.InRange(double.Parse(
                    (await PropertyText(slider, "Value"))!,
                    System.Globalization.CultureInfo.InvariantCulture),
                6.999,
                7.001);

            await fixture.CallResultAsync("invokeAction", new ActionRequest
            {
                Ref = entry,
                Pattern = "value",
                Args = new ValueDto(ValueKind.String, "android-live", null, null, false),
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("android-live", await PropertyText(entry, "Text"));

            var assets = await fixture.CallResultAsync("getAssets");
            var assetUri = Assert.Single(assets.GetProperty("assets").EnumerateArray()
                .Select(value => value.GetString()!), value =>
                    value.EndsWith("xamlmcp-fixture.txt", StringComparison.Ordinal));
            var asset = await fixture.CallResultAsync(
                "openAsset", new OpenAssetRequest { Uri = assetUri });
            Assert.Equal("XamlMcp MAUI Android packaged asset fixture.",
                Encoding.UTF8.GetString(asset.GetProperty("data").GetBytesFromBase64()).Trim());

            await AssertError("input", new InputRequest
            {
                Ref = entry,
                Kind = "click",
                Mechanism = "raw",
                Observe = new ObserveOptionsDto { Enabled = false },
            }, "unsupported-capability");
            await AssertError("getTree", new TreeRequest { Scope = "native" },
                "unsupported-capability");
            await AssertError("search", new SearchRequest { PseudoClass = ":pressed" },
                "unsupported-capability");
        }
        finally
        {
            await fixture.DisconnectAsync();
        }
    }

    private async Task<string?> PropertyText(NodeRef reference, string name)
        => (await fixture.CallResultAsync("getProps", new PropsRequest
            {
                Ref = reference,
                Filter = name,
            })).GetProperty("properties").EnumerateArray()
            .Single(row => row.GetProperty("name").GetString() == name)
            .GetProperty("value").GetProperty("text").GetString();

    private async Task AssertError(string method, object parameters, string code)
    {
        var error = await fixture.CallErrorAsync(method, parameters);
        Assert.Contains(code, error.ToString(), StringComparison.Ordinal);
    }

    private static void AssertPng(JsonElement image)
    {
        Assert.Equal("png", image.GetProperty("format").GetString());
        Assert.True(image.GetProperty("pixelWidth").GetInt32() > 0);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4e, 0x47 },
            image.GetProperty("data").GetBytesFromBase64()[..4]);
    }

    private static NodeRef Ref(long snapshot, int node) => new(snapshot, node);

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
