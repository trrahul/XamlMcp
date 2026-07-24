using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using XamlMcp.Protocol;
using XamlMcp.Tests.Mcp;
using Xunit;
using static XamlMcp.Tests.Mcp.LiveMcpSupport;

namespace XamlMcp.Tests.Live;

public sealed class AvaloniaPackageConsumerTests
{
    [AvaloniaPackageConsumerFact]
    public async Task Package_Only_Release_Consumer_Should_Complete_The_AppBuilder_Workflow()
    {
        var consumerDll = Environment.GetEnvironmentVariable(
            "XAMLMCP_AVALONIA_CONSUMER_DLL")!;
        Assert.Equal("1", Environment.GetEnvironmentVariable("XAML_MCP"));
        Assert.True(Path.IsPathFullyQualified(consumerDll));
        Assert.True(File.Exists(consumerDll));

        var discoveryDirectory = Path.Combine(
            Path.GetTempPath(), $"xamlmcp-avalonia-package-{Guid.NewGuid():N}");
        Directory.CreateDirectory(discoveryDirectory);
        var start = new ProcessStartInfo("dotnet", $"\"{consumerDll}\"")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment["XAML_MCP"] = "1";
        start.Environment["XAML_MCP_DIR"] = discoveryDirectory;
        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("Could not launch the Avalonia package consumer.");
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            var credential = await PollForDiscoveryAsync(discoveryDirectory, process.Id);
            Assert.False(string.IsNullOrWhiteSpace(credential.Token));
            Assert.False(string.IsNullOrWhiteSpace(credential.PipeName));
            Assert.Single(Directory.EnumerateFiles(discoveryDirectory, "*.json"));

            var repoRoot = LocateRepoRoot();
            var serverDll = BuildOutputPath(
                repoRoot, "src", "XamlMcp.Server", "XamlMcp.Server.dll");
            var transport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Name = "xamlmcp-avalonia-package-consumer",
                Command = "dotnet",
                Arguments = [serverDll],
                EnvironmentVariables = new Dictionary<string, string?>
                {
                    ["XAML_MCP_DIR"] = discoveryDirectory,
                },
            });
            await using var client = await McpClient.CreateAsync(transport);

            var attached = await CallText(client, "attach", new() { ["pid"] = process.Id });
            Assert.Contains("\"frameworkId\":\"avalonia\"", attached.Replace(" ", ""),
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
                block.Text.Contains("xamlmcp-avalonia-consumer-asset", StringComparison.Ordinal));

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

        throw new TimeoutException(
            $"Avalonia package discovery file '{path}' did not become valid.");
    }

    private static async Task<JsonElement> PollForTreeAsync(McpClient client, string name)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            var tree = JsonDocument.Parse(await CallText(client, "tree")).RootElement.Clone();
            if (FindNodeIdByName(tree, name) is not null)
            {
                return tree;
            }
            await Task.Delay(50);
        }

        throw new TimeoutException($"Avalonia package consumer did not publish '{name}'.");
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

    private static Dictionary<string, object?> Ref(
        long snapshotId, int nodeId, Dictionary<string, object?>? rest = null)
    {
        var arguments = rest ?? new Dictionary<string, object?>();
        arguments["snapshotId"] = snapshotId;
        arguments["nodeId"] = nodeId;
        return arguments;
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
