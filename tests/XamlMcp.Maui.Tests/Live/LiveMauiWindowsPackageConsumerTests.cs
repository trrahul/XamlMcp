using System.Text;
using System.Text.Json;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Maui.Tests.Live;

[Collection(MauiLiveCollection.Name)]
public sealed class LiveMauiWindowsPackageConsumerTests
{
    [MauiWindowsConsumerFact]
    public async Task Fresh_Package_Consumer_Should_Complete_The_Public_Windows_Workflow()
    {
        var executable = Environment.GetEnvironmentVariable("XAMLMCP_MAUI_WINDOWS_CONSUMER_EXE")!;
        Assert.True(Path.IsPathFullyQualified(executable));
        Assert.True(File.Exists(executable));

        await using var host = await MauiProcessFixture.StartAsync(hostPath: executable);
        var capabilities = await host.CallResultAsync("getCapabilities");
        Assert.Equal("maui", capabilities.GetProperty("frameworkId").GetString());

        var tree = await host.CallResultAsync("getTree", new TreeRequest { Scope = "logical" });
        var snapshotId = tree.GetProperty("snapshotId").GetInt64();
        var entry = Ref(snapshotId, LiveMauiAgentTests.RequireNodeId(tree, "consumerEntry"));
        var invoke = Ref(snapshotId, LiveMauiAgentTests.RequireNodeId(tree, "consumerInvokeButton"));
        var mutation = Ref(snapshotId, LiveMauiAgentTests.RequireNodeId(tree, "consumerMutationButton"));
        var status = Ref(snapshotId, LiveMauiAgentTests.RequireNodeId(tree, "consumerStatus"));

        var written = await host.CallResultAsync("setProp", new SetPropRequest
        {
            Ref = entry,
            Name = "Text",
            Value = new ValueDto(ValueKind.String, "package-set", null, null, false),
            Observe = new ObserveOptionsDto { Enabled = false },
        });
        Assert.Equal("package-set", written.GetProperty("effectiveValue").GetProperty("text").GetString());

        var screenshot = await host.CallResultAsync("screenshot", new ScreenshotRequest { Ref = entry });
        Assert.Equal("png", screenshot.GetProperty("format").GetString());
        Assert.True(screenshot.GetProperty("pixelWidth").GetInt32() > 0);

        await host.CallResultAsync("input", new InputRequest
        {
            Ref = entry,
            Kind = "click",
            Mechanism = "raw",
            Observe = new ObserveOptionsDto { Enabled = false },
        });
        await host.CallResultAsync("input", new InputRequest
        {
            Ref = entry,
            Kind = "key",
            Key = "A",
            Modifiers = "control",
            Mechanism = "raw",
            Observe = new ObserveOptionsDto { Enabled = false },
        });
        await host.CallResultAsync("input", new InputRequest
        {
            Ref = entry,
            Kind = "type",
            Text = "package-input",
            Mechanism = "raw",
            Observe = new ObserveOptionsDto { Enabled = false },
        });
        await Task.Delay(200);
        Assert.Equal("package-input", PropertyText(
            await host.CallResultAsync("getProps", new PropsRequest { Ref = entry, Filter = "Text" }),
            "Text"));

        await host.CallResultAsync("invokeAction", new ActionRequest
        {
            Ref = invoke,
            Pattern = "invoke",
            Observe = new ObserveOptionsDto { Enabled = false },
        });
        Assert.Equal("Invoked", PropertyText(
            await host.CallResultAsync("getProps", new PropsRequest { Ref = status, Filter = "Text" }),
            "Text"));

        var observed = await host.CallResultAsync("invokeAction", new ActionRequest
        {
            Ref = mutation,
            Pattern = "command",
            Observe = new ObserveOptionsDto { SettleMs = 0, Snapshot = "window" },
        });
        Assert.True(observed.GetProperty("digest").GetProperty("nodesAddedTotal").GetInt32() > 0);

        var assets = await host.CallResultAsync("getAssets");
        var assetUri = Assert.Single(assets.GetProperty("assets").EnumerateArray()
            .Select(value => value.GetString()!), value =>
                value.EndsWith("consumer-fixture.txt", StringComparison.Ordinal));
        var asset = await host.CallResultAsync("openAsset", new OpenAssetRequest { Uri = assetUri });
        Assert.Equal("XamlMcp MAUI package consumer asset.",
            Encoding.UTF8.GetString(asset.GetProperty("data").GetBytesFromBase64()).Trim());
    }

    private static NodeRef Ref(long snapshotId, int nodeId) => new(snapshotId, nodeId);

    private static string? PropertyText(JsonElement props, string name)
        => props.GetProperty("properties").EnumerateArray()
            .Single(row => row.GetProperty("name").GetString() == name)
            .GetProperty("value").GetProperty("text").GetString();
}
