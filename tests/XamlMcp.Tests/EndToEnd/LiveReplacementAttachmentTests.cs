using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using XamlMcp.Tests.Mcp;
using Xunit;
using static XamlMcp.Tests.Mcp.LiveMcpSupport;

namespace XamlMcp.Tests.EndToEnd;

public sealed class LiveReplacementAttachmentTests
{
    [Fact]
    public async Task Avalonia_Rebuild_Restart_Should_Reattach_And_Reject_The_Old_Exact_Reference()
    {
        using var discovery = new TempDiscoveryDirectory();
        var root = LocateRepoRoot();
        var appDll = BuildOutputPath(root, "samples", "SampleApp", "SampleApp.dll");
        var serverDll = BuildOutputPath(root, "src", "XamlMcp.Server", "XamlMcp.Server.dll");
        using var first = StartApp(appDll, discovery.Path);
        Process? second = null;
        try
        {
            await PollForFileAsync(
                Path.Combine(discovery.Path, $"{first.Id}.json"),
                TimeSpan.FromSeconds(15));
            var transport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Name = "xamlmcp-avalonia-replacement",
                Command = "dotnet",
                Arguments = [serverDll],
                EnvironmentVariables = new Dictionary<string, string?>
                {
                    ["XAML_MCP_DIR"] = discovery.Path,
                },
            });
            await using var client = await McpClient.CreateAsync(transport);
            var direct = JsonDocument.Parse(await CallText(
                client,
                "attach",
                new() { ["pid"] = first.Id })).RootElement.Clone();
            var oldInstanceId = direct.GetProperty("attachment").GetProperty("instanceId").GetString();
            var tree = JsonDocument.Parse(await CallText(client, "tree")).RootElement.Clone();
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
            second = StartApp(appDll, discovery.Path);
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
        }
    }

    private static Process StartApp(string appDll, string discoveryDirectory)
    {
        var start = new ProcessStartInfo("dotnet", $"\"{appDll}\" --headless")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment["XAML_MCP"] = "1";
        start.Environment["XAML_MCP_DIR"] = discoveryDirectory;
        var process = Process.Start(start)
            ?? throw new InvalidOperationException("Failed to start the Avalonia sample.");
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return process;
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
