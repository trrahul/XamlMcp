using System.Text.Json;
using ModelContextProtocol.Protocol;
using XamlMcp.PackageConsumerSupport;
using Xunit;

namespace XamlMcp.Maui.Tests.Live;

public sealed class LiveMauiAndroidPackageConsumerTests
{
    [AndroidPackageConsumerFact]
    public async Task Fresh_Package_Consumer_Should_Complete_The_Public_Android_Workflow()
    {
        var packageId = RequireEnvironment("XAMLMCP_MAUI_ANDROID_CONSUMER_PACKAGE");
        var serial = RequireEnvironment("XAMLMCP_ANDROID_DEVICE");
        var expectScreenshot = RequireEnvironment("XAMLMCP_ANDROID_EXPECT_SCREENSHOT") == "1";
        await using var mcp = await PackagedServerMcp.CreateAsync(
            discoveryDirectory: null,
            ["--android-package", packageId, "--android-device", serial]);

        var app = await PollForAppAsync(mcp, candidate =>
            candidate.TryGetProperty("package", out var value)
            && value.GetString() == packageId);
        var capabilities = JsonDocument.Parse(await mcp.CallTextAsync(
            "attach", new Dictionary<string, object?>
            {
                ["instanceId"] = app.GetProperty("instanceId").GetString(),
            })).RootElement;
        Assert.Equal("maui", capabilities.GetProperty("frameworkId").GetString());
        Assert.Equal(
            expectScreenshot,
            capabilities.GetProperty("tools").GetProperty("screenshot").GetBoolean());

        var tree = JsonDocument.Parse(await mcp.CallTextAsync(
            "tree", new Dictionary<string, object?> { ["scope"] = "logical" })).RootElement;
        var snapshot = tree.GetProperty("snapshotId").GetInt64();
        var entry = RequireNodeId(tree, "consumerEntry");
        var invoke = RequireNodeId(tree, "consumerInvokeButton");
        var mutation = RequireNodeId(tree, "consumerMutationButton");

        await mcp.CallTextAsync("set-prop", Ref(snapshot, entry, new()
        {
            ["name"] = "Text", ["value"] = "android-package-set", ["settleMs"] = 0,
        }));
        Assert.Contains("android-package-set", await mcp.CallTextAsync(
            "props", Ref(snapshot, entry, new() { ["filter"] = "Text" })),
            StringComparison.Ordinal);

        var screenshot = await mcp.CallAsync("screenshot", Ref(snapshot, entry));
        if (expectScreenshot)
        {
            Assert.NotEqual(true, screenshot.IsError);
            Assert.Equal("image/png",
                Assert.Single(screenshot.Content.OfType<ImageContentBlock>()).MimeType);
        }
        else
        {
            Assert.Equal(true, screenshot.IsError);
            Assert.Contains(screenshot.Content.OfType<TextContentBlock>(), block =>
                block.Text.Contains("unsupported-capability", StringComparison.Ordinal));
        }

        await mcp.CallTextAsync("input", Ref(snapshot, invoke, new()
        {
            ["kind"] = "click", ["mechanism"] = "routed", ["settleMs"] = 0,
        }));
        var observed = JsonDocument.Parse(await mcp.CallTextAsync(
            "action", Ref(snapshot, mutation, new()
            {
                ["pattern"] = "command", ["settleMs"] = 0, ["snapshot"] = "window",
            }))).RootElement;
        Assert.True(observed.GetProperty("digest").GetProperty("nodesAddedTotal").GetInt32() > 0);

        var assets = JsonDocument.Parse(await mcp.CallTextAsync("assets")).RootElement;
        var fixture = assets.GetProperty("assets").EnumerateArray()
            .Select(value => value.GetString()!)
            .Single(uri => uri.EndsWith("consumer-fixture.txt", StringComparison.Ordinal));
        var asset = await mcp.CallAsync("open-asset", new Dictionary<string, object?>
        {
            ["uri"] = fixture,
        });
        Assert.Contains(asset.Content.OfType<TextContentBlock>(), block =>
            block.Text.Contains(
                "XamlMcp MAUI Android package consumer asset.", StringComparison.Ordinal));
    }

    private static string RequireEnvironment(string name)
        => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"{name} is required.");

    private static async Task<JsonElement> PollForAppAsync(
        PackagedServerMcp mcp, Func<JsonElement, bool> predicate)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(45);
        while (DateTime.UtcNow < deadline)
        {
            using var document = JsonDocument.Parse(await mcp.CallTextAsync("list-apps"));
            var match = document.RootElement.GetProperty("apps").EnumerateArray()
                .FirstOrDefault(predicate);
            if (match.ValueKind != JsonValueKind.Undefined) return match.Clone();
            await Task.Delay(250);
        }
        throw new TimeoutException("The MAUI Android package consumer was not listed.");
    }

    private static Dictionary<string, object?> Ref(
        long snapshotId, int nodeId, Dictionary<string, object?>? rest = null)
    {
        var arguments = rest ?? [];
        arguments["snapshotId"] = snapshotId;
        arguments["nodeId"] = nodeId;
        return arguments;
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
            foreach (var child in element.EnumerateArray())
            {
                try { return RequireNodeId(child, name); }
                catch (InvalidOperationException) { }
            }
        throw new InvalidOperationException($"Node '{name}' was not found.");
    }
}
