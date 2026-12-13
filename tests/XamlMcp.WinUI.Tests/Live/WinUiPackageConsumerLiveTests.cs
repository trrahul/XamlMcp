using System.Diagnostics;
using System.IO;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using XamlMcp.PackageConsumerSupport;
using Xunit;

namespace XamlMcp.WinUI.Tests.Live;

[Collection(LiveWinUiCollection.Name)]
public sealed class WinUiPackageConsumerLiveTests
{
    [WinUiConsumerFact]
    public async Task Published_Package_Consumer_Should_Attach_Act_And_Read_Assets()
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
        Assert.Equal("winui", capabilities.GetProperty("frameworkId").GetString());

        var tree = JsonDocument.Parse(await mcp.CallTextAsync(
            "tree", new Dictionary<string, object?> { ["scope"] = "visual" })).RootElement;
        var snapshotId = tree.GetProperty("snapshotId").GetInt64();
        var button = RequireNodeId(tree, "consumerButton");
        var count = RequireNodeId(tree, "consumerCount");
        var close = RequireNodeId(tree, "consumerCloseButton");

        await mcp.CallTextAsync("set-prop", Ref(snapshotId, count, new()
        {
            ["owner"] = "TextBlock", ["name"] = "Text", ["value"] = "41",
            ["settleMs"] = 0,
        }));
        Assert.Equal("41", await ReadTextAsync(mcp, snapshotId, count));

        var screenshot = await mcp.CallAsync("screenshot");
        Assert.Equal("image/png",
            Assert.Single(screenshot.Content.OfType<ImageContentBlock>()).MimeType);

        // Asserted separately: one assertion after both would let a no-op input backend pass.
        var inputResult = await mcp.CallTextAsync("input", Ref(snapshotId, button, new()
        {
            ["kind"] = "click", ["settleMs"] = 0,
        }));
        using var input = JsonDocument.Parse(inputResult);
        Assert.Equal("raw", input.RootElement.GetProperty("mechanism").GetString());
        Assert.Equal("consumerButton", input.RootElement.GetProperty("targetName").GetString());
        var afterInput = await WaitForTextAsync(mcp, snapshotId, count, "1");
        Assert.Contains(afterInput, new[] { "1", "41" });
        await mcp.CallTextAsync("action", Ref(snapshotId, button, new()
        {
            ["pattern"] = "invoke", ["settleMs"] = 0,
        }));
        Assert.Equal(afterInput == "1" ? "2" : "1",
            await ReadTextAsync(mcp, snapshotId, count));

        var assets = JsonDocument.Parse(await mcp.CallTextAsync("assets")).RootElement;
        var fixture = assets.GetProperty("assets").EnumerateArray()
            .Select(value => value.GetString()!)
            .Single(uri => uri.EndsWith("fixture.txt", StringComparison.OrdinalIgnoreCase));
        var asset = await mcp.CallAsync("open-asset", new Dictionary<string, object?>
        {
            ["uri"] = fixture,
        });
        Assert.Contains(asset.Content.OfType<TextContentBlock>(), block =>
            block.Text.Contains("xamlmcp-winui-consumer-asset", StringComparison.Ordinal));

        // Only a managed shutdown removes the discovery credential; the run-proof kill does not.
        Assert.False(consumer.HasExited, "The package consumer exited before the shutdown request.");
        var closing = await mcp.CallAsync("action", Ref(snapshotId, close, new()
        {
            ["pattern"] = "invoke", ["settleMs"] = 0,
        }));
        if (closing.IsError == true)
        {
            Assert.Contains(closing.Content.OfType<TextContentBlock>(), block =>
                block.Text.Contains("agent-disconnected", StringComparison.Ordinal));
        }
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

    private static async Task<string?> WaitForTextAsync(
        PackagedServerMcp mcp,
        long snapshotId,
        int nodeId,
        string expected)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        string? actual;
        do
        {
            actual = await ReadTextAsync(mcp, snapshotId, nodeId);
            if (string.Equals(expected, actual, StringComparison.Ordinal)) { return actual; }
            await Task.Delay(50);
        } while (DateTime.UtcNow < deadline);
        return actual;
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
        throw new TimeoutException("The WinUI package consumer was not listed.");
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
