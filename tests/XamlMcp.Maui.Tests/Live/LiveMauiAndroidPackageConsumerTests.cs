using System.Text;
using System.Text.Json;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Maui.Tests.Live;

public sealed class LiveMauiAndroidPackageConsumerTests
{
    [AndroidPackageConsumerFact]
    public async Task Fresh_Package_Consumer_Should_Complete_The_Public_Android_Workflow()
    {
        var packageId = Environment.GetEnvironmentVariable(
            "XAMLMCP_MAUI_ANDROID_CONSUMER_PACKAGE")!;
        var fixture = new AndroidAdbFixture(packageId, buildHost: false);
        await fixture.InitializeAsync();
        try
        {
            await fixture.ConnectAsync();
            var capabilities = await fixture.CallResultAsync("getCapabilities");
            Assert.Equal("maui", capabilities.GetProperty("frameworkId").GetString());
            var screenshotExpected = AndroidScreenshotExpectation.Current;
            Assert.Equal(
                screenshotExpected,
                capabilities.GetProperty("tools").GetProperty("screenshot").GetBoolean());
            Assert.False(capabilities.GetProperty("tools").GetProperty("input-raw").GetBoolean());

            var tree = await fixture.CallResultAsync(
                "getTree", new TreeRequest { Scope = "logical" });
            var snapshot = tree.GetProperty("snapshotId").GetInt64();
            var entry = Ref(snapshot,
                LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "consumerEntry"));
            var invoke = Ref(snapshot,
                LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "consumerInvokeButton"));
            var mutation = Ref(snapshot,
                LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "consumerMutationButton"));
            var status = Ref(snapshot,
                LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "consumerStatus"));

            var written = await fixture.CallResultAsync("setProp", new SetPropRequest
            {
                Ref = entry,
                Name = "Text",
                Value = new ValueDto(ValueKind.String, "android-package-set", null, null, false),
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("android-package-set",
                written.GetProperty("effectiveValue").GetProperty("text").GetString());

            if (screenshotExpected)
            {
                var screenshot = await fixture.CallResultAsync(
                    "screenshot", new ScreenshotRequest { Ref = entry });
                Assert.Equal("png", screenshot.GetProperty("format").GetString());
                Assert.True(screenshot.GetProperty("pixelWidth").GetInt32() > 0);
            }
            else
            {
                var error = await fixture.CallErrorAsync(
                    "screenshot", new ScreenshotRequest { Ref = entry });
                Assert.Contains(
                    "unsupported-capability", error.ToString(), StringComparison.Ordinal);
            }

            var input = await fixture.CallResultAsync("input", new InputRequest
            {
                Ref = invoke,
                Kind = "click",
                Mechanism = "routed",
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("routed", input.GetProperty("mechanism").GetString());
            Assert.Equal("Invoked", await PropertyText(fixture, status, "Text"));

            await fixture.CallResultAsync("invokeAction", new ActionRequest
            {
                Ref = entry,
                Pattern = "value",
                Args = new ValueDto(ValueKind.String, "android-package-action", null, null, false),
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("android-package-action", await PropertyText(fixture, entry, "Text"));

            var assets = await fixture.CallResultAsync("getAssets");
            var assetUri = Assert.Single(assets.GetProperty("assets").EnumerateArray()
                .Select(value => value.GetString()!), value =>
                    value.EndsWith("consumer-fixture.txt", StringComparison.Ordinal));
            var asset = await fixture.CallResultAsync(
                "openAsset", new OpenAssetRequest { Uri = assetUri });
            Assert.Equal("XamlMcp MAUI Android package consumer asset.",
                Encoding.UTF8.GetString(asset.GetProperty("data").GetBytesFromBase64()).Trim());

            var observed = await fixture.CallResultAsync("invokeAction", new ActionRequest
            {
                Ref = mutation,
                Pattern = "command",
                Observe = new ObserveOptionsDto { SettleMs = 0, Snapshot = "window" },
            });
            Assert.True(observed.GetProperty("digest")
                .GetProperty("nodesAddedTotal").GetInt32() > 0);
            Assert.NotEmpty(observed.GetProperty("snapshot").GetProperty("tree")
                .GetProperty("roots").EnumerateArray());
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    private static NodeRef Ref(long snapshotId, int nodeId) => new(snapshotId, nodeId);

    private static async Task<string?> PropertyText(
        AndroidAdbFixture fixture,
        NodeRef reference,
        string name)
        => (await fixture.CallResultAsync("getProps", new PropsRequest
            {
                Ref = reference,
                Filter = name,
            })).GetProperty("properties").EnumerateArray()
            .Single(row => row.GetProperty("name").GetString() == name)
            .GetProperty("value").GetProperty("text").GetString();
}
