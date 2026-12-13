using System.Text;
using System.Text.Json;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Maui.Tests.Live;

[Collection(AndroidPhysicalCollection.Name)]
public sealed class LiveMauiAndroidPhysicalTests
{
    [AndroidPhysicalFact]
    public async Task Physical_Device_Should_Exercise_Platform_Capabilities_And_Reconnect_Cleanly()
    {
        var fixture = new AndroidAdbFixture();
        await fixture.InitializeAsync();
        try
        {
            Assert.True(fixture.ApiLevel >= 26);
            Assert.False(fixture.IsEmulator);

            await fixture.ConnectAsync();
            var capabilities = await fixture.CallResultAsync("getCapabilities");
            Assert.Equal("maui", capabilities.GetProperty("frameworkId").GetString());
            Assert.True(capabilities.GetProperty("tools").GetProperty("screenshot").GetBoolean());
            Assert.True(capabilities.GetProperty("tools").GetProperty("input").GetBoolean());
            Assert.True(capabilities.GetProperty("tools").GetProperty("action").GetBoolean());

            var tree = await fixture.CallResultAsync(
                "getTree", new TreeRequest { Scope = "logical" });
            var snapshot = tree.GetProperty("snapshotId").GetInt64();
            var button = Target(snapshot,
                LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "runButton"));
            var status = Target(snapshot,
                LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "statusLabel"));
            var entry = Target(snapshot,
                LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "nameEntry"));
            var mutation = Target(snapshot,
                LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "mutationButton"));
            var marker = Target(snapshot,
                LiveMauiAndroidCapabilityTests.RequireNodeId(tree, "renderMarker"));

            AssertPng(await fixture.CallResultAsync("screenshot", new ScreenshotRequest()));
            AssertPng(await fixture.CallResultAsync(
                "screenshot", new ScreenshotRequest { Target = marker }));

            var input = await fixture.CallResultAsync("input", new InputRequest
            {
                Target = button,
                Kind = "click",
                Mechanism = "routed",
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("routed", input.GetProperty("mechanism").GetString());
            Assert.Equal("Ran: from-android", await PropertyText(fixture, status, "Text"));

            await fixture.CallResultAsync("invokeAction", new ActionRequest
            {
                Target = button,
                Pattern = "command",
                Observe = new ObserveOptionsDto { Enabled = false },
            });
            Assert.Equal("Ran: from-android", await PropertyText(fixture, status, "Text"));

            var platformAction = await fixture.CallResultAsync(
                "invokeAction", new ActionRequest
                {
                    Target = entry,
                    Pattern = "value",
                    Args = new ValueDto(
                        ValueKind.String, "physical-platform-action", null, null, false),
                    Observe = new ObserveOptionsDto { Enabled = false },
                });
            Assert.Equal("value", platformAction.GetProperty("pattern").GetString());
            Assert.Equal("physical-platform-action",
                platformAction.GetProperty("state").GetProperty("text").GetString());
            Assert.Equal("physical-platform-action",
                await PropertyText(fixture, entry, "Text"));

            var assets = await fixture.CallResultAsync("getAssets");
            var assetUri = Assert.Single(assets.GetProperty("assets").EnumerateArray()
                .Select(value => value.GetString()!), value =>
                    value.EndsWith("xamlmcp-fixture.txt", StringComparison.Ordinal));
            var asset = await fixture.CallResultAsync(
                "openAsset", new OpenAssetRequest { Uri = assetUri });
            Assert.Equal("XamlMcp MAUI Android packaged asset fixture.",
                Encoding.UTF8.GetString(asset.GetProperty("data").GetBytesFromBase64()).Trim());

            var observed = await fixture.CallResultAsync("invokeAction", new ActionRequest
            {
                Target = mutation,
                Pattern = "command",
                Observe = new ObserveOptionsDto { SettleMs = 0, Snapshot = "window" },
            });
            Assert.True(observed.GetProperty("digest")
                .GetProperty("nodesAddedTotal").GetInt32() > 0);
            Assert.NotEmpty(observed.GetProperty("snapshot").GetProperty("tree")
                .GetProperty("roots").EnumerateArray());
            await fixture.DisconnectAsync();

            Assert.False(await fixture.HasOwnedForwardAsync());
            await fixture.ReconnectDeviceAsync();
            Assert.False(await fixture.HasOwnedForwardAsync());

            await fixture.ConnectAsync();
            Assert.Equal("maui", (await fixture.CallResultAsync("getCapabilities"))
                .GetProperty("frameworkId").GetString());
            await fixture.DisconnectAsync();
            Assert.False(await fixture.HasOwnedForwardAsync());

            var previous = fixture.Descriptor;
            var replacement = await fixture.RestartAsync();
            Assert.NotEqual(previous.DevicePid, replacement.DevicePid);
            Assert.NotEqual(previous.ProcessStartMarker, replacement.ProcessStartMarker);
            Assert.NotEqual(previous.Token, replacement.Token);
            Assert.False(await fixture.HasOwnedForwardAsync());
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    private static async Task<string?> PropertyText(
        AndroidAdbFixture fixture,
        TargetDto target,
        string name)
        => (await fixture.CallResultAsync("getProps", new PropsRequest
            {
                Target = target,
                Filter = name,
            })).GetProperty("properties").EnumerateArray()
            .Single(row => row.GetProperty("name").GetString() == name)
            .GetProperty("value").GetProperty("text").GetString();

    private static void AssertPng(JsonElement image)
    {
        Assert.Equal("png", image.GetProperty("format").GetString());
        Assert.True(image.GetProperty("pixelWidth").GetInt32() > 0);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4e, 0x47 },
            image.GetProperty("data").GetBytesFromBase64()[..4]);
    }

    private static TargetDto Target(long snapshotId, int nodeId)
        => new() { SnapshotId = snapshotId, NodeId = nodeId };
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AndroidPhysicalCollection
{
    public const string Name = "MAUI Android physical";
}
