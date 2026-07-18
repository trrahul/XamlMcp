using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace XamlMcp.Tests.EndToEnd;

/// <summary>
/// The design §11 end-to-end: boot the PUBLIC sample (samples/SampleApp) and run the full
/// inspect → set-prop → input+digest → screenshot → verify loop through the real MCP server.
/// LiveMcpTests proves the 15-tool surface against TestHost; this test proves the shipped
/// sample's wiring — what a user who follows the README actually runs.
/// </summary>
public class LiveSampleAppTests : IDisposable
{
    private readonly string _discoveryDir =
        Path.Combine(Path.GetTempPath(), "xamlmcp-sample-e2e", Path.GetRandomFileName());

    public void Dispose()
    {
        try
        {
            Directory.Delete(_discoveryDir, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
        }
        catch (IOException)
        {
            // A straggling child handle; the OS temp cleaner owns the leftovers.
        }
    }

    [Fact]
    public async Task A_Real_Mcp_Client_Should_Run_The_Full_Loop_Against_SampleApp()
    {
        Directory.CreateDirectory(_discoveryDir);
        var repoRoot = LocateRepoRoot();
        var sampleDll = Path.Combine(repoRoot, "samples", "SampleApp", "bin", Configuration, "net10.0", "SampleApp.dll");
        var serverDll = Path.Combine(repoRoot, "src", "XamlMcp.Server", "bin", Configuration, "net10.0", "XamlMcp.Server.dll");

        var startInfo = new ProcessStartInfo("dotnet", $"\"{sampleDll}\" --headless")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.Environment["XAML_MCP"] = "1";
        startInfo.Environment["XAML_MCP_DIR"] = _discoveryDir;

        using var sample = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Failed to start the SampleApp process.");
        try
        {
            var discoveryPath = Path.Combine(_discoveryDir, $"{sample.Id}.json");
            await PollForFileAsync(discoveryPath, TimeSpan.FromSeconds(15));
            var discoveryJson = await File.ReadAllTextAsync(discoveryPath);
            var instance = XamlMcp.Protocol.DiscoveryReader.TryRead(discoveryJson)
                ?? throw new InvalidOperationException("Discovery file did not parse.");

            var transport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Name = "xamlmcp-sample-e2e",
                Command = "dotnet",
                Arguments = [serverDll],
                EnvironmentVariables = new Dictionary<string, string?>
                {
                    ["XAML_MCP_DIR"] = _discoveryDir,
                },
            });
            await using var client = await McpClient.CreateAsync(transport);

            // The documented public flow: list-apps first, then attach - and the listing must
            // never expose the credential pair the discovery file holds.
            var apps = await CallText(client, "list-apps");
            Assert.Contains($"\"pid\":{sample.Id}", apps.Replace(" ", ""), StringComparison.Ordinal);
            Assert.DoesNotContain(instance.Token, apps, StringComparison.Ordinal);
            Assert.DoesNotContain(instance.PipeName, apps, StringComparison.Ordinal);

            await CallText(client, "attach", new() { ["pid"] = sample.Id });

            var tree = JsonDocument.Parse(await CallText(client, "tree")).RootElement;
            var snapshotId = tree.GetProperty("snapshotId").GetInt64();
            var counterTextId = RequireNodeId(tree, "counterText");
            var incrementButtonId = RequireNodeId(tree, "incrementButton");
            var inputBoxId = RequireNodeId(tree, "inputBox");
            var headingId = RequireNodeId(tree, "heading");
            var commandButtonId = RequireNodeId(tree, "commandButton");
            var commandStatusId = RequireNodeId(tree, "commandStatus");

            // Inspect: props baseline, styles resolve under the Fluent theme, the window
            // resource is visible from a node inside it.
            var props = await CallText(client, "props",
                Ref(snapshotId, counterTextId, new() { ["filter"] = "Text" }));
            Assert.Contains("\"text\":\"0\"", props.Replace(" ", ""), StringComparison.Ordinal);
            var styles = await CallText(client, "styles", Ref(snapshotId, headingId));
            Assert.False(string.IsNullOrWhiteSpace(styles));
            var resources = await CallText(client, "resources", Ref(snapshotId, headingId));
            Assert.Contains("AccentBrush", resources, StringComparison.Ordinal);

            // set-prop + read-back. No owner: "Text" is unambiguous on a TextBox (its
            // TextProperty is an AddOwner of TextBlock's - the registered owner identity
            // stays TextBlock, so owner:"TextBox" would match nothing).
            await CallText(client, "set-prop", Ref(snapshotId, inputBoxId, new()
            {
                ["name"] = "Text",
                ["value"] = "sample-e2e",
                ["settleMs"] = 0,
            }));
            var written = await CallText(client, "props",
                Ref(snapshotId, inputBoxId, new() { ["filter"] = "Text" }));
            Assert.Contains("sample-e2e", written, StringComparison.Ordinal);

            // input + digest: the §8.5 observe cycle through the FULL stack — the click's
            // effect (counterText 0 -> 1) must come back in the same tool result.
            var click = JsonDocument.Parse(await CallText(client, "input", Ref(snapshotId, incrementButtonId, new()
            {
                ["kind"] = "click",
                ["settleMs"] = 100,
            }))).RootElement;
            var digest = click.GetProperty("digest");
            // TryGetProperty: null old/new values are omitted keys (null-omitting profile),
            // and unrelated changes (e.g. :pressed class flips) ride in the same digest.
            Assert.Contains(
                digest.GetProperty("propertyChanges").EnumerateArray(),
                change => change.GetProperty("node").TryGetProperty("name", out var nodeName)
                          && nodeName.GetString() == "counterText"
                          && change.GetProperty("property").GetString() == "text"
                          && change.TryGetProperty("oldValue", out var oldValue)
                          && oldValue.GetString() == "0"
                          && change.TryGetProperty("newValue", out var newValue)
                          && newValue.GetString() == "1");

            // action: the bound command runs with its XAML-declared parameter.
            await CallText(client, "action", Ref(snapshotId, commandButtonId, new()
            {
                ["pattern"] = "command",
                ["settleMs"] = 0,
            }));
            var status = await CallText(client, "props",
                Ref(snapshotId, commandStatusId, new() { ["filter"] = "Text" }));
            Assert.Contains("ran:sample-42", status, StringComparison.Ordinal);

            // screenshot → verify: real pixels from the sample.
            var shot = await client.CallToolAsync("screenshot");
            Assert.NotEqual(true, shot.IsError);
            var image = Assert.Single(shot.Content.OfType<ImageContentBlock>());
            Assert.Equal("image/png", image.MimeType);
            var png = image.DecodedData.ToArray();
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png[..4]);

            // The sample's own asset round-trips.
            var asset = await client.CallToolAsync(
                "open-asset",
                new Dictionary<string, object?> { ["uri"] = "avares://SampleApp/Assets/greeting.txt" });
            Assert.NotEqual(true, asset.IsError);
            Assert.Contains(
                asset.Content.OfType<TextContentBlock>(),
                block => block.Text.Contains("hello-from-sampleapp", StringComparison.Ordinal));
        }
        finally
        {
            try
            {
                sample.Kill(entireProcessTree: true);
                // Bounded wait so the class Dispose's directory delete cannot race the dying
                // process's own discovery-file cleanup.
                sample.WaitForExit(5000);
            }
            catch (InvalidOperationException)
            {
                // Already exited.
            }
        }
    }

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

#if DEBUG
    private const string Configuration = "Debug";
#else
    private const string Configuration = "Release";
#endif
}
