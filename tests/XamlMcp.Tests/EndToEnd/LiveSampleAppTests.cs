using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using XamlMcp.Tests.Mcp;
using Xunit;
using static XamlMcp.Tests.Mcp.LiveMcpSupport;

namespace XamlMcp.Tests.EndToEnd;

/// <summary>
/// Boots the public sample (samples/SampleApp) and runs the full inspect → set-prop →
/// input+digest → screenshot → verify loop through the real MCP server. LiveMcpTests proves the
/// tool surface against TestHost; this test proves the shipped sample's wiring — what a user who
/// follows the README actually runs.
/// </summary>
public class LiveSampleAppTests : IDisposable
{
    private readonly TempDiscoveryDirectory _discovery = new();

    public void Dispose()
    {
        try
        {
            _discovery.Dispose();
        }
        catch (IOException)
        {
            // A straggling child handle; the OS temp cleaner owns the leftovers.
        }
    }

    [Fact]
    public async Task A_Real_Mcp_Client_Should_Run_The_Full_Loop_Against_SampleApp()
    {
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
        startInfo.Environment["XAML_MCP_DIR"] = _discovery.Path;

        using var sample = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Failed to start the SampleApp process.");
        try
        {
            var discoveryPath = Path.Combine(_discovery.Path, $"{sample.Id}.json");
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
                    ["XAML_MCP_DIR"] = _discovery.Path,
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
            using (var sourceProps = JsonDocument.Parse(await CallText(client, "props",
                Ref(snapshotId, incrementButtonId, new() { ["filter"] = "Content" }))))
            {
                var source = sourceProps.RootElement.GetProperty("sourceLocation");
                Assert.Equal("MainWindow.axaml", Path.GetFileName(
                    source.GetProperty("source").GetString()));
                Assert.True(source.GetProperty("line").GetInt32() > 0);
                Assert.True(source.GetProperty("column").GetInt32() > 0);
            }
            var styles = await CallText(client, "styles", Ref(snapshotId, headingId));
            Assert.False(string.IsNullOrWhiteSpace(styles));
            var resources = await CallText(client, "resources", Ref(snapshotId, headingId));
            Assert.Contains("AccentBrush", resources, StringComparison.Ordinal);

            // set-prop + read-back. owner: TextBlock — TextBox.Text is an AddOwner of
            // TextBlock's property, and the loaded pages also register TextSearch's attached
            // Text, making the bare name ambiguous by design.
            await CallText(client, "set-prop", Ref(snapshotId, inputBoxId, new()
            {
                ["name"] = "Text",
                ["owner"] = "TextBlock",
                ["value"] = "sample-e2e",
                ["settleMs"] = 0,
            }));
            var written = await CallText(client, "props",
                Ref(snapshotId, inputBoxId, new() { ["filter"] = "Text" }));
            Assert.Contains("sample-e2e", written, StringComparison.Ordinal);

            // input + digest: the observe cycle through the full stack — the click's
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

    private static Dictionary<string, object?> Ref(
        long snapshotId, int nodeId, Dictionary<string, object?>? rest = null)
    {
        var arguments = rest ?? new Dictionary<string, object?>();
        arguments["target"] = new { snapshotId, nodeId };
        return arguments;
    }

#if DEBUG
    private const string Configuration = "Debug";
#else
    private const string Configuration = "Release";
#endif
}
