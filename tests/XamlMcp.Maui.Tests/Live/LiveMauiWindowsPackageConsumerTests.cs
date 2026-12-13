using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using XamlMcp.PackageConsumerSupport;
using Xunit;

namespace XamlMcp.Maui.Tests.Live;

[Collection(MauiLiveCollection.Name)]
public sealed class LiveMauiWindowsPackageConsumerTests
{
    [MauiWindowsConsumerFact]
    public async Task Fresh_Package_Consumer_Should_Complete_The_Public_Windows_Workflow()
    {
        var pid = int.Parse(RequireEnvironment("XAMLMCP_PACKAGE_CONSUMER_PID"));
        using var consumer = Process.GetProcessById(pid);
        // Retain the original process handle before shutdown; a later PID lookup can
        // race a successful exit and cannot reliably report its exit code.
        _ = consumer.Handle;
        var discovery = RequireEnvironment("XAMLMCP_PACKAGE_DISCOVERY_DIR");
        await using var mcp = await PackagedServerMcp.CreateAsync(discovery);
        var app = await PollForAppAsync(mcp, candidate =>
            candidate.TryGetProperty("pid", out var value) && value.GetInt32() == pid);
        var capabilities = JsonDocument.Parse(await mcp.CallTextAsync(
            "attach", new Dictionary<string, object?>
            {
                ["instanceId"] = app.GetProperty("instanceId").GetString(),
            })).RootElement;
        Assert.Equal("maui", capabilities.GetProperty("frameworkId").GetString());

        var tree = JsonDocument.Parse(await mcp.CallTextAsync(
            "tree", new Dictionary<string, object?> { ["scope"] = "logical" })).RootElement;
        var snapshot = tree.GetProperty("snapshotId").GetInt64();
        var entry = RequireNodeId(tree, "consumerEntry");
        var invoke = RequireNodeId(tree, "consumerInvokeButton");
        var mutation = RequireNodeId(tree, "consumerMutationButton");
        var close = RequireNodeId(tree, "consumerCloseButton");
        var status = RequireNodeId(tree, "consumerStatus");
        Assert.Equal("Ready", await ReadTextAsync(mcp, snapshot, status));

        await mcp.CallTextAsync("set-prop", Ref(snapshot, entry, new()
        {
            ["name"] = "Text", ["value"] = "package-set", ["settleMs"] = 0,
        }));
        Assert.Contains("package-set", await mcp.CallTextAsync(
            "props", Ref(snapshot, entry, new() { ["filter"] = "Text" })),
            StringComparison.Ordinal);

        var screenshot = await mcp.CallAsync("screenshot", Ref(snapshot, entry));
        Assert.Equal("image/png",
            Assert.Single(screenshot.Content.OfType<ImageContentBlock>()).MimeType);
        // Asserted separately: only the action's digest was checked, so input could be a no-op.
        await mcp.CallTextAsync("input", Ref(snapshot, invoke, new()
        {
            ["kind"] = "click", ["mechanism"] = "raw", ["settleMs"] = 0,
        }));
        Assert.Equal("Invoked", await ReadTextAsync(mcp, snapshot, status));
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
            block.Text.Contains("XamlMcp MAUI package consumer asset.", StringComparison.Ordinal));

        // The credential is removed by ProcessExit cleanup, which the run-proof kill never reaches.
        Assert.False(consumer.HasExited, "The package consumer exited before the shutdown request.");
        await mcp.CallTextAsync("action", Ref(snapshot, close, new()
        {
            ["pattern"] = "invoke", ["settleMs"] = 0,
        }));
        await consumer.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(0, consumer.ExitCode);
        await PollForCleanupAsync(discovery);
    }

    private static async Task<string?> ReadTextAsync(
        PackagedServerMcp mcp, long snapshotId, int nodeId)
    {
        var props = JsonDocument.Parse(await mcp.CallTextAsync(
            "props", Ref(snapshotId, nodeId, new() { ["filter"] = "Text" }))).RootElement;
        return props.GetProperty("properties").EnumerateArray()
            .Single(row => row.GetProperty("name").GetString() == "Text")
            .GetProperty("value").GetProperty("text").GetString();
    }

    private static async Task PollForCleanupAsync(string directory)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            if (!Directory.EnumerateFiles(directory, "*.json").Any()) return;
            await Task.Delay(100);
        }
        Assert.Empty(Directory.EnumerateFiles(directory, "*.json"));
    }

    private static string RequireEnvironment(string name)
        => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"{name} is required.");

    private static async Task<JsonElement> PollForAppAsync(
        PackagedServerMcp mcp, Func<JsonElement, bool> predicate)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            using var document = JsonDocument.Parse(await mcp.CallTextAsync("list-apps"));
            var match = document.RootElement.GetProperty("apps").EnumerateArray()
                .FirstOrDefault(predicate);
            if (match.ValueKind != JsonValueKind.Undefined) return match.Clone();
            await Task.Delay(100);
        }
        throw new TimeoutException("The MAUI Windows package consumer was not listed.");
    }

    private static Dictionary<string, object?> Ref(
        long snapshotId, int nodeId, Dictionary<string, object?>? rest = null)
    {
        var arguments = rest ?? [];
        arguments["target"] = new { snapshotId, nodeId };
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
