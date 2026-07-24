using System.Diagnostics;
using System.IO;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using XamlMcp.Protocol;
using Xunit;
using static XamlMcp.Wpf.Tests.Live.LiveWpfMcpTests;

namespace XamlMcp.Wpf.Tests.Live;

public sealed class WpfPackageConsumerTests
{
    [WpfPackageConsumerFact]
    public async Task Package_Only_Debug_Consumer_Should_Complete_The_Public_Workflow()
    {
        var consumerDll = Environment.GetEnvironmentVariable("XAMLMCP_WPF_CONSUMER_DLL")!;
        Assert.True(Path.IsPathFullyQualified(consumerDll));
        Assert.True(File.Exists(consumerDll));

        var discoveryDirectory = Path.Combine(
            Path.GetTempPath(), $"xamlmcp-wpf-package-{Guid.NewGuid():N}");
        Directory.CreateDirectory(discoveryDirectory);
        var start = new ProcessStartInfo("dotnet", $"\"{consumerDll}\"")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment["XAML_MCP_DIR"] = discoveryDirectory;
        start.Environment["XAMLMCP_PACKAGE_CONSUMER"] = "1";
        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("Could not launch the WPF package consumer.");
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            var credential = await PollForDiscoveryAsync(discoveryDirectory, process.Id);
            Assert.False(string.IsNullOrWhiteSpace(credential.Token));
            Assert.False(string.IsNullOrWhiteSpace(credential.PipeName));
            Assert.Single(Directory.EnumerateFiles(discoveryDirectory, "*.json"));

            var transport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Name = "xamlmcp-wpf-package-consumer",
                Command = "dotnet",
                Arguments = [WpfProcessFixture.ServerOutputPath()],
                EnvironmentVariables = new Dictionary<string, string?>
                {
                    ["XAML_MCP_DIR"] = discoveryDirectory,
                },
            });
            await using var client = await McpClient.CreateAsync(transport);

            var attached = await CallText(client, "attach", new() { ["pid"] = process.Id });
            Assert.Contains("\"frameworkId\":\"wpf\"", attached.Replace(" ", ""),
                StringComparison.Ordinal);

            var tree = await PollForTreeAsync(client, "statusLabel");
            var snapshotId = tree.GetProperty("snapshotId").GetInt64();
            var statusLabel = RequireNodeId(tree, "statusLabel");
            var runButton = RequireNodeId(tree, "runButton");

            Assert.Equal("ready", await ReadTextAsync(client, snapshotId, statusLabel));
            await CallText(client, "set-prop", Ref(snapshotId, statusLabel, new()
            {
                ["owner"] = "TextBlock",
                ["name"] = "Text",
                ["value"] = "package-set",
                ["settleMs"] = 0,
            }));
            Assert.Equal("package-set", await ReadTextAsync(client, snapshotId, statusLabel));

            var screenshot = await client.CallToolAsync("screenshot");
            Assert.NotEqual(true, screenshot.IsError);
            var image = Assert.Single(screenshot.Content.OfType<ImageContentBlock>());
            Assert.Equal("image/png", image.MimeType);
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4e, 0x47 },
                image.DecodedData.ToArray()[..4]);

            var assets = JsonDocument.Parse(await CallText(client, "assets")).RootElement;
            var fixture = assets.GetProperty("assets").EnumerateArray()
                .Select(value => value.GetString()!)
                .Single(uri => uri.EndsWith("Assets/fixture.txt", StringComparison.OrdinalIgnoreCase));
            var opened = await client.CallToolAsync(
                "open-asset", new Dictionary<string, object?> { ["uri"] = fixture });
            Assert.NotEqual(true, opened.IsError);
            Assert.Contains(opened.Content.OfType<TextContentBlock>(), block =>
                block.Text.Contains("xamlmcp-wpf-consumer-asset", StringComparison.Ordinal));

            await CallText(client, "action", Ref(snapshotId, runButton, new()
            {
                ["pattern"] = "invoke",
                ["settleMs"] = 0,
            }));
            Assert.Equal("ran", await ReadTextAsync(client, snapshotId, statusLabel));
            await CallText(client, "input", Ref(snapshotId, runButton, new()
            {
                ["kind"] = "click",
                ["settleMs"] = 0,
            }));

            await CallText(client, "set-prop", Ref(snapshotId, statusLabel, new()
            {
                ["owner"] = "TextBlock",
                ["name"] = "Text",
                ["value"] = "close",
                ["settleMs"] = 0,
            }));
            await CallText(client, "action", Ref(snapshotId, runButton, new()
            {
                ["pattern"] = "invoke",
                ["settleMs"] = 0,
            }));
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal(0, process.ExitCode);
            await PollForCleanupAsync(discoveryDirectory);
        }
        finally
        {
            TryKill(process);
            TryDelete(discoveryDirectory);
        }
    }

    private static async Task<DiscoveryInstanceDto> PollForDiscoveryAsync(string directory, int pid)
    {
        var path = Path.Combine(directory, $"{pid}.json");
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                if (File.Exists(path)
                    && DiscoveryReader.TryRead(await File.ReadAllTextAsync(path)) is { } instance
                    && instance.Pid == pid)
                {
                    return instance;
                }
            }
            catch (IOException)
            {
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"WPF package discovery file '{path}' did not become valid.");
    }

    private static async Task<JsonElement> PollForTreeAsync(McpClient client, string name)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            var tree = JsonDocument.Parse(await CallText(client, "tree")).RootElement.Clone();
            if (FindNodeId(tree, name) is not null)
            {
                return tree;
            }
            await Task.Delay(50);
        }

        throw new TimeoutException($"WPF package consumer did not publish '{name}'.");
    }

    private static async Task<string?> ReadTextAsync(
        McpClient client, long snapshotId, int nodeId)
    {
        var props = JsonDocument.Parse(await CallText(
            client, "props", Ref(snapshotId, nodeId, new() { ["filter"] = "Text" }))).RootElement;
        return props.GetProperty("properties").EnumerateArray()
            .Single(row => row.GetProperty("name").GetString() == "Text")
            .GetProperty("value").GetProperty("text").GetString();
    }

    private static int RequireNodeId(JsonElement element, string name)
        => FindNodeId(element, name)
            ?? throw new InvalidOperationException($"Node '{name}' was not found.");

    private static int? FindNodeId(JsonElement element, string name)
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
                if (FindNodeId(property.Value, name) is { } found)
                {
                    return found;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in element.EnumerateArray())
            {
                if (FindNodeId(child, name) is { } found)
                {
                    return found;
                }
            }
        }
        return null;
    }

    private static async Task PollForCleanupAsync(string directory)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            if (!Directory.EnumerateFiles(directory, "*.json").Any())
            {
                return;
            }
            await Task.Delay(100);
        }
        Assert.Empty(Directory.EnumerateFiles(directory, "*.json"));
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(5_000);
            }
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static void TryDelete(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
