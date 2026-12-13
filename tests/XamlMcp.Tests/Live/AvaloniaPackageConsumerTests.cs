using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using XamlMcp.PackageConsumerSupport;
using Xunit;
using static XamlMcp.Tests.Mcp.LiveMcpSupport;

namespace XamlMcp.Tests.Live;

public sealed class AvaloniaPackageConsumerTests
{
    [AvaloniaPackageConsumerFact]
    public async Task Package_Only_Release_Consumer_Should_Complete_The_AppBuilder_Workflow()
    {
        var pid = RequirePid();
        using var consumer = Process.GetProcessById(pid);
        // Retain the original process handle before shutdown; a later PID lookup can
        // race a successful exit.
        _ = consumer.Handle;
        var discoveryDirectory = RequireEnvironment("XAMLMCP_PACKAGE_DISCOVERY_DIR");
        await using var mcp = await PackagedServerMcp.CreateAsync(discoveryDirectory);

        var app = await PollForAppAsync(mcp, candidate =>
            candidate.TryGetProperty("pid", out var value) && value.GetInt32() == pid);
        var instanceId = app.GetProperty("instanceId").GetString()!;
        var attached = await mcp.CallTextAsync("attach", new Dictionary<string, object?>
        {
            ["instanceId"] = instanceId,
        });
        Assert.Contains("\"frameworkId\":\"avalonia\"", attached.Replace(" ", ""),
            StringComparison.Ordinal);

        var tree = await PollForTreeAsync(mcp, "statusLabel");
        var snapshotId = tree.GetProperty("snapshotId").GetInt64();
        var status = RequireNodeId(tree, "statusLabel");
        var button = RequireNodeId(tree, "runButton");
        Assert.Equal("ready", await ReadTextAsync(mcp, snapshotId, status));
        using (var props = JsonDocument.Parse(await mcp.CallTextAsync(
            "props", Ref(snapshotId, button, new() { ["filter"] = "Content" }))))
        {
            var source = props.RootElement.GetProperty("sourceLocation");
            Assert.Equal("MainWindow.axaml", Path.GetFileName(
                source.GetProperty("source").GetString()));
            Assert.True(source.GetProperty("line").GetInt32() > 0);
        }

        await mcp.CallTextAsync("set-prop", Ref(snapshotId, status, new()
        {
            ["owner"] = "TextBlock", ["name"] = "Text", ["value"] = "package-set",
            ["settleMs"] = 0,
        }));
        Assert.Equal("package-set", await ReadTextAsync(mcp, snapshotId, status));

        var screenshot = await mcp.CallAsync("screenshot");
        Assert.NotEqual(true, screenshot.IsError);
        Assert.Equal("image/png",
            Assert.Single(screenshot.Content.OfType<ImageContentBlock>()).MimeType);

        // Asserted separately with a reset between: both mutations produce the same "ran" text.
        await mcp.CallTextAsync("input", Ref(snapshotId, button, new()
        {
            ["kind"] = "click", ["settleMs"] = 0,
        }));
        Assert.Equal("ran", await ReadTextAsync(mcp, snapshotId, status));
        await mcp.CallTextAsync("set-prop", Ref(snapshotId, status, new()
        {
            ["owner"] = "TextBlock", ["name"] = "Text", ["value"] = "ready",
            ["settleMs"] = 0,
        }));
        await mcp.CallTextAsync("action", Ref(snapshotId, button, new()
        {
            ["pattern"] = "invoke", ["settleMs"] = 0,
        }));
        Assert.Equal("ran", await ReadTextAsync(mcp, snapshotId, status));

        var assets = JsonDocument.Parse(await mcp.CallTextAsync("assets")).RootElement;
        var fixture = assets.GetProperty("assets").EnumerateArray()
            .Select(value => value.GetString()!)
            .Single(uri => uri.EndsWith("Assets/fixture.txt", StringComparison.OrdinalIgnoreCase));
        var opened = await mcp.CallAsync("open-asset", new Dictionary<string, object?>
        {
            ["uri"] = fixture,
        });
        Assert.Contains(opened.Content.OfType<TextContentBlock>(), block =>
            block.Text.Contains("xamlmcp-avalonia-consumer-asset", StringComparison.Ordinal));

        Assert.False(consumer.HasExited, "The package consumer exited before the shutdown request.");
        await mcp.CallTextAsync("set-prop", Ref(snapshotId, status, new()
        {
            ["owner"] = "TextBlock", ["name"] = "Text", ["value"] = "close",
            ["settleMs"] = 0,
        }));
        var close = await mcp.CallAsync("action", Ref(snapshotId, button, new()
        {
            ["pattern"] = "invoke", ["settleMs"] = 0,
        }));
        if (close.IsError == true)
        {
            Assert.Contains(close.Content.OfType<TextContentBlock>(), block =>
                block.Text.Contains("agent-disconnected", StringComparison.Ordinal));
        }
        await consumer.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
        // The launching proof script checks the exit code: Unix cannot retrieve it
        // for this test process's non-child consumer.
        await PollForCleanupAsync(discoveryDirectory);
    }

    private static int RequirePid()
        => int.Parse(RequireEnvironment("XAMLMCP_PACKAGE_CONSUMER_PID"));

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
        throw new TimeoutException("The Avalonia package consumer was not listed.");
    }

    private static async Task<JsonElement> PollForTreeAsync(
        PackagedServerMcp mcp, string name)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            var tree = JsonDocument.Parse(await mcp.CallTextAsync("tree")).RootElement.Clone();
            if (FindNodeIdByName(tree, name) is not null) return tree;
            await Task.Delay(100);
        }
        throw new TimeoutException($"The Avalonia package consumer did not publish '{name}'.");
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

    private static Dictionary<string, object?> Ref(
        long snapshotId, int nodeId, Dictionary<string, object?>? rest = null)
    {
        var arguments = rest ?? [];
        arguments["target"] = new { snapshotId, nodeId };
        return arguments;
    }

    private static async Task PollForCleanupAsync(string directory)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            if (!Directory.EnumerateFiles(directory, "*.json").Any()) return;
            await Task.Delay(100);
        }
        Assert.Empty(Directory.EnumerateFiles(directory, "*.json"));
    }
}
