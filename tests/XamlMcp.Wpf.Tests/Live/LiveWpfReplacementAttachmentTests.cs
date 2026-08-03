using System.Diagnostics;
using System.IO;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace XamlMcp.Wpf.Tests.Live;

public sealed class LiveWpfReplacementAttachmentTests
{
    [Fact]
    public async Task Wpf_Rebuild_Restart_Should_Reattach_And_Reject_The_Old_Exact_Reference()
    {
        var discovery = Path.Combine(Path.GetTempPath(), "xamlmcp-wpf-replacement-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(discovery);
        var appDll = WpfProcessFixture.OutputPath("samples", "WpfSampleApp", "WpfSampleApp.dll");
        using var first = StartApp(appDll, discovery);
        Process? second = null;
        try
        {
            await PollForDiscoveryAsync(discovery, first.Id);
            var transport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Name = "xamlmcp-wpf-replacement",
                Command = "dotnet",
                Arguments = [WpfProcessFixture.ServerOutputPath()],
                EnvironmentVariables = new Dictionary<string, string?> { ["XAML_MCP_DIR"] = discovery },
            });
            await using var client = await McpClient.CreateAsync(transport);
            var direct = JsonDocument.Parse(await CallText(
                client,
                "attach",
                new() { ["pid"] = first.Id })).RootElement.Clone();
            var oldInstanceId = direct.GetProperty("attachment").GetProperty("instanceId").GetString();
            var tree = await ReadyTreeAsync(client, "counterText");
            var oldSnapshotId = tree.GetProperty("snapshotId").GetInt64();
            var oldNodeId = RequireNodeId(tree, "counterText");
            var initialFailures = JsonDocument.Parse(await CallText(client, "failures")).RootElement;
            var oldFailureCursor = initialFailures.GetProperty("nextCursor");
            var oldFailureScope = oldFailureCursor.GetProperty("scope").GetString();
            var oldFailureVersion = oldFailureCursor.GetProperty("version").GetInt64();

            var replacementWait = client.CallToolAsync("attach", new Dictionary<string, object?>
            {
                ["waitForReplacement"] = true,
                ["timeoutMs"] = 20_000,
            });
            Stop(first);
            second = StartApp(appDll, discovery);
            var replacementResult = await replacementWait;
            var replacementText = replacementResult.Content.OfType<TextContentBlock>().Single().Text;
            Assert.False(replacementResult.IsError == true, replacementText);
            using var replacement = JsonDocument.Parse(replacementText);
            var attachment = replacement.RootElement.GetProperty("attachment");
            Assert.True(attachment.GetProperty("replacement").GetBoolean());
            Assert.NotEqual(oldInstanceId, attachment.GetProperty("instanceId").GetString());

            var stale = await client.CallToolAsync("props", new Dictionary<string, object?>
            {
                ["target"] = new { snapshotId = oldSnapshotId, nodeId = oldNodeId },
            });
            Assert.True(stale.IsError == true);
            Assert.Contains(
                "stale-snapshot",
                stale.Content.OfType<TextContentBlock>().Single().Text,
                StringComparison.Ordinal);

            var staleFailures = await client.CallToolAsync("failures", new Dictionary<string, object?>
            {
                ["cursor"] = new { scope = oldFailureScope, version = oldFailureVersion },
            });
            Assert.True(staleFailures.IsError == true);
            Assert.Contains(
                "stale-failure-cursor",
                staleFailures.Content.OfType<TextContentBlock>().Single().Text,
                StringComparison.Ordinal);

            var changed = await CallText(client, "set-prop", new()
            {
                ["target"] = new { name = "counterText", type = "TextBlock" },
                ["owner"] = "TextBlock",
                ["name"] = "Text",
                ["value"] = "replacement-ready",
                ["settleMs"] = 0,
            });
            Assert.Contains("\"digest\"", changed, StringComparison.Ordinal);
        }
        finally
        {
            if (second is not null) Stop(second);
            Stop(first);
            try { Directory.Delete(discovery, recursive: true); } catch (IOException) { }
        }
    }

    private static Process StartApp(string appDll, string discovery)
    {
        var start = new ProcessStartInfo("dotnet", $"\"{appDll}\" --hidden")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment["XAML_MCP_DIR"] = discovery;
        var process = Process.Start(start)
            ?? throw new InvalidOperationException("Failed to start the WPF sample.");
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return process;
    }

    private static async Task PollForDiscoveryAsync(string directory, int pid)
    {
        var file = Path.Combine(directory, $"{pid}.json");
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(file)) return;
            await Task.Delay(100);
        }
        throw new TimeoutException($"WPF discovery file '{file}' did not appear.");
    }

    private static async Task<JsonElement> ReadyTreeAsync(McpClient client, string name)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        do
        {
            var tree = JsonDocument.Parse(await CallText(client, "tree")).RootElement.Clone();
            if (FindNodeId(tree, name) is not null) return tree;
            await Task.Delay(50);
        } while (DateTime.UtcNow < deadline);
        throw new TimeoutException($"WPF node '{name}' did not appear.");
    }

    private static int RequireNodeId(JsonElement tree, string name)
        => FindNodeId(tree, name) ?? throw new InvalidOperationException($"'{name}' not found.");

    private static int? FindNodeId(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("name", out var nodeName)
                && nodeName.GetString() == name
                && element.TryGetProperty("nodeId", out var nodeId)) return nodeId.GetInt32();
            foreach (var property in element.EnumerateObject())
                if (FindNodeId(property.Value, name) is { } found) return found;
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var child in element.EnumerateArray())
                if (FindNodeId(child, name) is { } found) return found;
        return null;
    }

    private static async Task<string> CallText(
        McpClient client,
        string tool,
        Dictionary<string, object?>? arguments = null)
    {
        var result = await client.CallToolAsync(tool, arguments);
        var text = result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text ?? "";
        Assert.False(result.IsError == true, $"{tool} failed: {text}");
        return text;
    }

    private static void Stop(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            process.WaitForExit(5_000);
        }
        catch (InvalidOperationException)
        {
        }
    }
}
