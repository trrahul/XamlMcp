using System.Diagnostics;
using System.Text;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Tests.EndToEnd;

/// <summary>
/// The M8 exit criterion (roadmap): a REAL MCP client — the SDK's own <see cref="McpClient"/>
/// over stdio — lists and calls every tool against a live instrumented app. The chain under
/// test is the full production stack: McpClient → stdio → XamlMcp.Server exe → named pipe →
/// TestHost's in-process agent. No in-process shortcuts anywhere.
/// </summary>
public class LiveMcpTests : IDisposable
{
    /// <summary>All 15 tools the server must advertise (design §7 + list-apps/attach).</summary>
    private static readonly string[] ExpectedTools =
    [
        "list-apps", "attach", "tree", "search", "ancestors", "props", "set-prop",
        "styles", "resources", "pseudo-class", "screenshot", "input", "action",
        "assets", "open-asset",
    ];

    private readonly string _discoveryDir =
        Path.Combine(Path.GetTempPath(), "xamlmcp-mcp-e2e", Path.GetRandomFileName());

    public void Dispose()
    {
        try
        {
            Directory.Delete(_discoveryDir, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }

    [Fact]
    public async Task A_Real_Mcp_Client_Should_Drive_TestHost_Through_The_Server()
    {
        Directory.CreateDirectory(_discoveryDir);
        var repoRoot = LocateRepoRoot();
        var testHostDll = BuildOutputPath(repoRoot, "tests", "TestHost", "TestHost.dll");
        var serverDll = BuildOutputPath(repoRoot, "src", "XamlMcp.Server", "XamlMcp.Server.dll");

        var startInfo = new ProcessStartInfo("dotnet", $"\"{testHostDll}\" --headless")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.Environment["XAML_MCP"] = "1";
        startInfo.Environment["XAML_MCP_DIR"] = _discoveryDir;

        using var testHost = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Failed to start the TestHost process.");
        try
        {
            // The agent's discovery file is the precondition for list-apps seeing the app.
            var discoveryPath = Path.Combine(_discoveryDir, $"{testHost.Id}.json");
            await PollForFileAsync(discoveryPath, TimeSpan.FromSeconds(15));
            var discoveryJson = await File.ReadAllTextAsync(discoveryPath);
            var instance = DiscoveryReader.TryRead(discoveryJson)
                ?? throw new InvalidOperationException("Discovery file did not parse.");

            var transport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Name = "xamlmcp-e2e",
                Command = "dotnet",
                Arguments = [serverDll],
                EnvironmentVariables = new Dictionary<string, string?>
                {
                    ["XAML_MCP_DIR"] = _discoveryDir,
                },
            });

            await using var client = await McpClient.CreateAsync(transport);

            // 1. Every design tool is advertised.
            var tools = await client.ListToolsAsync();
            Assert.Equal(
                ExpectedTools.OrderBy(n => n, StringComparer.Ordinal),
                tools.Select(t => t.Name).OrderBy(n => n, StringComparer.Ordinal));

            // 2. list-apps sees TestHost and leaks no credentials.
            var apps = await CallText(client, "list-apps");
            Assert.Contains($"\"pid\":{testHost.Id}", apps.Replace(" ", ""));
            Assert.DoesNotContain(instance.Token, apps, StringComparison.Ordinal);
            Assert.DoesNotContain(instance.PipeName, apps, StringComparison.Ordinal);

            // 3. attach reports the agent's capabilities.
            var caps = await CallText(client, "attach", new() { ["pid"] = testHost.Id });
            Assert.Contains("avalonia", caps, StringComparison.Ordinal);

            // 4. search FIRST — it mints a snapshot of its own (§6), so it must precede the
            //    tree whose refs the rest of the drive uses.
            var search = await CallText(client, "search", new() { ["name"] = "counterText" });
            Assert.Contains("counterText", search, StringComparison.Ordinal);

            // 5. tree — the LAST snapshot-minting call; all later refs come from it, and
            //    every mutating call below uses snapshot:"none" (the default) so the refs
            //    stay valid throughout (§6).
            var tree = JsonDocument.Parse(await CallText(client, "tree")).RootElement;
            var snapshotId = tree.GetProperty("snapshotId").GetInt64();
            var counterTextId = RequireNodeId(tree, "counterText");
            var incrementButtonId = RequireNodeId(tree, "incrementButton");
            var commandButtonId = RequireNodeId(tree, "commandButton");
            var commandStatusId = RequireNodeId(tree, "commandStatus");

            var ancestors = await CallText(client, "ancestors", Ref(snapshotId, counterTextId));
            Assert.Contains("Window", ancestors, StringComparison.Ordinal);

            // 6. props / styles / resources.
            var props = await CallText(client, "props",
                Ref(snapshotId, counterTextId, new() { ["filter"] = "Text" }));
            Assert.Contains("\"name\":\"Text\"", props.Replace(" ", ""), StringComparison.Ordinal);
            var styles = await CallText(client, "styles", Ref(snapshotId, counterTextId));
            Assert.False(string.IsNullOrWhiteSpace(styles));
            var resources = await CallText(client, "resources");
            Assert.False(string.IsNullOrWhiteSpace(resources));

            // 7. input click → counter increments (settleMs 0: no digest under test here).
            await CallText(client, "input", Ref(snapshotId, incrementButtonId, new()
            {
                ["kind"] = "click",
                ["settleMs"] = 0,
            }));
            var counter = await CallText(client, "props",
                Ref(snapshotId, counterTextId, new() { ["filter"] = "Text" }));
            Assert.Contains("\"text\":\"1\"", counter.Replace(" ", ""), StringComparison.Ordinal);

            // 8. action (command pattern) → commandStatus shows the parameter run.
            await CallText(client, "action", Ref(snapshotId, commandButtonId, new()
            {
                ["pattern"] = "command",
                ["settleMs"] = 0,
            }));
            var status = await CallText(client, "props",
                Ref(snapshotId, commandStatusId, new() { ["filter"] = "Text" }));
            Assert.Contains("ran:42", status, StringComparison.Ordinal);

            // 9. pseudo-class on and off.
            await CallText(client, "pseudo-class", Ref(snapshotId, incrementButtonId, new()
            {
                ["name"] = ":pointerover",
                ["on"] = true,
                ["settleMs"] = 0,
            }));
            await CallText(client, "pseudo-class", Ref(snapshotId, incrementButtonId, new()
            {
                ["name"] = ":pointerover",
                ["on"] = false,
                ["settleMs"] = 0,
            }));

            // 10. set-prop write + read-back.
            await CallText(client, "set-prop", Ref(snapshotId, counterTextId, new()
            {
                ["owner"] = "TextBlock",
                ["name"] = "Text",
                ["value"] = "mcp-e2e",
                ["settleMs"] = 0,
            }));
            var written = await CallText(client, "props",
                Ref(snapshotId, counterTextId, new() { ["filter"] = "Text" }));
            Assert.Contains("mcp-e2e", written, StringComparison.Ordinal);

            // 11. screenshot arrives as an IMAGE content block (design §5.4 — the SDK's
            //     fallback would have base64-text-serialized it).
            var shot = await client.CallToolAsync("screenshot");
            Assert.NotEqual(true, shot.IsError);
            var image = Assert.Single(shot.Content.OfType<ImageContentBlock>());
            Assert.Equal("image/png", image.MimeType);
            var png = image.DecodedData.ToArray();
            Assert.True(png.Length > 8);
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png[..4]);

            // 12. assets + open-asset (text decode path).
            const string assetUri = "avares://TestHost/Assets/sample.txt";
            var assets = await CallText(client, "assets");
            Assert.Contains(assetUri, assets, StringComparison.Ordinal);
            var asset = await client.CallToolAsync(
                "open-asset", new Dictionary<string, object?> { ["uri"] = assetUri });
            Assert.NotEqual(true, asset.IsError);
            Assert.Contains(
                asset.Content.OfType<TextContentBlock>(),
                block => block.Text.Contains("xamlmcp-test-asset", StringComparison.Ordinal));
        }
        finally
        {
            try
            {
                testHost.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Already exited.
            }
        }
    }

    /// <summary>Calls a tool, asserts success, and returns the first text block's content.</summary>
    private static async Task<string> CallText(
        McpClient client, string tool, Dictionary<string, object?>? arguments = null)
    {
        var result = await client.CallToolAsync(tool, arguments);
        var text = result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text ?? "";
        Assert.False(result.IsError == true, $"{tool} failed: {text}");
        return text;
    }

    private static Dictionary<string, object?> Ref(
        long snapshotId, int nodeId, Dictionary<string, object?>? rest = null)
    {
        var arguments = rest ?? new Dictionary<string, object?>();
        arguments["snapshotId"] = snapshotId;
        arguments["nodeId"] = nodeId;
        return arguments;
    }

    private static int RequireNodeId(JsonElement tree, string name)
        => FindNodeIdByName(tree, name)
           ?? throw new InvalidOperationException($"'{name}' not found in the tree response.");

    private static int? FindNodeIdByName(JsonElement node, string name)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            if (node.TryGetProperty("name", out var nameProp) &&
                nameProp.ValueKind == JsonValueKind.String &&
                nameProp.GetString() == name &&
                node.TryGetProperty("nodeId", out var idProp))
            {
                return idProp.GetInt32();
            }

            foreach (var property in node.EnumerateObject())
            {
                if (FindNodeIdByName(property.Value, name) is { } found)
                {
                    return found;
                }
            }
        }
        else if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in node.EnumerateArray())
            {
                if (FindNodeIdByName(item, name) is { } found)
                {
                    return found;
                }
            }
        }

        return null;
    }

    private static async Task PollForFileAsync(string path, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(path))
            {
                return;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"'{path}' did not appear within {timeout}.");
    }

    private static string LocateRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "XamlMcp.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException(
                "Could not locate the repo root (XamlMcp.slnx) above " + AppContext.BaseDirectory);
    }

    private static string BuildOutputPath(string repoRoot, string area, string project, string dll)
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        return Path.Combine(repoRoot, area, project, "bin", configuration, "net10.0", dll);
    }
}
