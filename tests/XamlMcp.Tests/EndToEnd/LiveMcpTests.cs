using System.Diagnostics;
using System.Text;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using XamlMcp.Protocol;
using XamlMcp.Tests.Mcp;
using XamlMcp.Tests.Shared;
using Xunit;
using static XamlMcp.Tests.Mcp.LiveMcpSupport;

namespace XamlMcp.Tests.EndToEnd;

/// <summary>
/// A real MCP client — the SDK's own <see cref="McpClient"/> over stdio — lists and calls every
/// tool against a live instrumented app. The chain under test is the full production stack:
/// McpClient → stdio → XamlMcp.Server exe → named pipe → TestHost's in-process agent. No
/// in-process shortcuts anywhere.
/// </summary>
public class LiveMcpTests : IDisposable
{
    /// <summary>Every tool declared by the server must cross the live MCP boundary.</summary>
    private static IReadOnlyList<string> ExpectedTools => McpToolSurface.Names;

    private readonly TempDiscoveryDirectory _discovery = new();

    public void Dispose() => _discovery.Dispose();

    [Fact]
    public async Task A_Real_Mcp_Client_Should_Drive_TestHost_Through_The_Server()
    {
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
        startInfo.Environment["XAML_MCP_DIR"] = _discovery.Path;

        using var testHost = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Failed to start the TestHost process.");
        try
        {
            // The agent's discovery file is the precondition for list-apps seeing the app.
            var discoveryPath = Path.Combine(_discovery.Path, $"{testHost.Id}.json");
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
                    ["XAML_MCP_DIR"] = _discovery.Path,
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

            // 4. Locator-only read + mutation before any discovery call. The first locator creates
            //    the registry's initial snapshot; the second must reuse it rather than minting an
            //    invisible snapshot.
            var locatorProps = await CallText(client, "props", new()
            {
                ["target"] = new { name = "counterText" },
                ["filter"] = "Text",
            });
            Assert.Contains("\"name\":\"Text\"", locatorProps.Replace(" ", ""), StringComparison.Ordinal);
            await CallText(client, "set-prop", new()
            {
                ["target"] = new { name = "counterText" },
                ["owner"] = "TextBlock",
                ["name"] = "Text",
                ["value"] = "locator-ready",
                ["settleMs"] = 0,
            });

            // An invoke schedules a delayed UI change and returns first; wait-for must poll until
            // the app makes the target visible rather than relying on an arbitrary test delay.
            await CallText(client, "action", new()
            {
                ["target"] = new { name = "asyncTrigger" },
                ["pattern"] = "invoke",
                ["settleMs"] = 0,
            });
            var waited = await CallText(client, "wait-for", new()
            {
                ["target"] = new { name = "asyncStateText" },
                ["condition"] = "visible",
                ["timeoutMs"] = 2_000,
                ["pollIntervalMs"] = 20,
            });
            Assert.Contains("\"satisfied\":true", waited.Replace(" ", ""), StringComparison.Ordinal);

            // 5. search FIRST — it mints a snapshot of its own, so it must precede the tree
            //    whose refs the rest of the drive uses.
            var search = await CallText(client, "search", new() { ["name"] = "counterText" });
            Assert.Contains("counterText", search, StringComparison.Ordinal);
            var searchSnapshotId = JsonDocument.Parse(search).RootElement.GetProperty("snapshotId").GetInt64();
            Assert.InRange(searchSnapshotId, 1, 9_007_199_254_740_991);

            // 6. tree — the LAST snapshot-minting call; all later refs come from it, and
            //    every mutating call below uses snapshot:"none" (the default) so the refs
            //    stay valid throughout.
            var tree = JsonDocument.Parse(await CallText(client, "tree")).RootElement;
            var snapshotId = tree.GetProperty("snapshotId").GetInt64();
            Assert.Equal(searchSnapshotId + 1, snapshotId);
            var counterTextId = RequireNodeId(tree, "counterText");
            var incrementButtonId = RequireNodeId(tree, "incrementButton");
            var commandButtonId = RequireNodeId(tree, "commandButton");
            var commandStatusId = RequireNodeId(tree, "commandStatus");
            var bindingHealthyId = RequireNodeId(tree, "bindingHealthy");
            var bindingMissingSourceId = RequireNodeId(tree, "bindingMissingSource");
            var bindingWrongPathId = RequireNodeId(tree, "bindingWrongPath");
            var bindingConverterFailureId = RequireNodeId(tree, "bindingConverterFailure");
            var failureTriggerId = RequireNodeId(tree, "failureTrigger");

            var ancestors = await CallText(client, "ancestors", Ref(snapshotId, counterTextId));
            Assert.Contains("Window", ancestors, StringComparison.Ordinal);

            // 7. props / styles / resources.
            var props = await CallText(client, "props",
                Ref(snapshotId, counterTextId, new() { ["filter"] = "Text" }));
            Assert.Contains("\"name\":\"Text\"", props.Replace(" ", ""), StringComparison.Ordinal);
            var styles = await CallText(client, "styles", Ref(snapshotId, counterTextId));
            Assert.False(string.IsNullOrWhiteSpace(styles));
            var resources = await CallText(client, "resources");
            Assert.False(string.IsNullOrWhiteSpace(resources));
            Assert.Contains("\"status\":\"active\"", (await CallText(
                client, "bindings", Ref(snapshotId, bindingHealthyId))).Replace(" ", ""));
            Assert.Contains("missing-source", await CallText(
                client, "bindings", Ref(snapshotId, bindingMissingSourceId)));
            Assert.Contains("path-error", await CallText(
                client, "bindings", Ref(snapshotId, bindingWrongPathId)));
            Assert.Contains("converter-error", await CallText(
                client, "bindings", Ref(snapshotId, bindingConverterFailureId)));

            var failureAction = JsonDocument.Parse(await CallText(client, "action",
                Ref(snapshotId, failureTriggerId, new() { ["pattern"] = "invoke" }))).RootElement;
            var failureCursor = failureAction.GetProperty("failureCursor");
            var failures = await CallText(client, "failures", new()
            {
                ["cursor"] = new
                {
                    scope = failureCursor.GetProperty("scope").GetString(),
                    version = failureCursor.GetProperty("version").GetInt64(),
                },
            });
            Assert.Contains("path-error", failures, StringComparison.Ordinal);

            // 8. input click → counter increments (settleMs 0: no digest under test here).
            await CallText(client, "input", Ref(snapshotId, incrementButtonId, new()
            {
                ["kind"] = "click",
                ["settleMs"] = 0,
            }));
            var counter = await CallText(client, "props",
                Ref(snapshotId, counterTextId, new() { ["filter"] = "Text" }));
            Assert.Contains("\"text\":\"1\"", counter.Replace(" ", ""), StringComparison.Ordinal);

            // 9. action (command pattern) → commandStatus shows the parameter run.
            await CallText(client, "action", Ref(snapshotId, commandButtonId, new()
            {
                ["pattern"] = "command",
                ["settleMs"] = 0,
            }));
            var status = await CallText(client, "props",
                Ref(snapshotId, commandStatusId, new() { ["filter"] = "Text" }));
            Assert.Contains("ran:42", status, StringComparison.Ordinal);

            // 10. Discover inactive pseudo-classes, then toggle a known name on and off.
            using var pseudoClasses = JsonDocument.Parse(await CallText(client, "pseudo-classes",
                Ref(snapshotId, incrementButtonId, new())));
            Assert.Contains(pseudoClasses.RootElement.GetProperty("pseudoClasses").EnumerateArray(),
                item => item.GetProperty("name").GetString() == ":pressed"
                    && item.GetProperty("isDeclared").GetBoolean());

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

            // 11. set-prop write + read-back.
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

            // 12. screenshot arrives as an IMAGE content block — the SDK's fallback would have
            //     base64-text-serialized it otherwise.
            var shot = await client.CallToolAsync(
                "screenshot", new Dictionary<string, object?> { ["includeNodeMap"] = true });
            Assert.NotEqual(true, shot.IsError);
            var image = Assert.Single(shot.Content.OfType<ImageContentBlock>());
            Assert.Equal("image/png", image.MimeType);
            var png = image.DecodedData.ToArray();
            Assert.True(png.Length > 8);
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png[..4]);

            // The map is a same-capture interaction surface: derive a hit-test point from it, then
            // use its refs directly for props/action without a tree or search discovery call.
            var metadata = JsonDocument.Parse(
                Assert.Single(shot.Content.OfType<TextContentBlock>()).Text).RootElement;
            var map = metadata.GetProperty("nodeMap").EnumerateArray().ToArray();
            static bool Named(JsonElement entry, string name)
                => entry.TryGetProperty("name", out var value) && value.GetString() == name;
            var mappedIncrement = Assert.Single(map, entry =>
                Named(entry, "incrementButton"));
            var mappedCounter = Assert.Single(map, entry =>
                Named(entry, "counterText"));
            var bounds = mappedIncrement.GetProperty("bounds");
            var hit = JsonDocument.Parse(await CallText(client, "hit-test", new()
            {
                ["x"] = bounds.GetProperty("x").GetDouble() + (bounds.GetProperty("width").GetDouble() / 2),
                ["y"] = bounds.GetProperty("y").GetDouble() + (bounds.GetProperty("height").GetDouble() / 2),
            })).RootElement;
            Assert.Contains(hit.GetProperty("entries").EnumerateArray(), entry =>
                Named(entry, "incrementButton"));

            static Dictionary<string, object?> MappedRef(JsonElement entry) => new()
            {
                ["target"] = new
                {
                    snapshotId = entry.GetProperty("reference").GetProperty("snapshotId").GetInt64(),
                    nodeId = entry.GetProperty("reference").GetProperty("nodeId").GetInt32(),
                },
            };

            var mappedPropsArguments = MappedRef(mappedCounter);
            mappedPropsArguments["filter"] = "Text";
            Assert.Contains("mcp-e2e", await CallText(client, "props", mappedPropsArguments));
            var mappedActionArguments = MappedRef(mappedIncrement);
            mappedActionArguments["pattern"] = "invoke";
            mappedActionArguments["settleMs"] = 0;
            await CallText(client, "action", mappedActionArguments);

            // 13. assets + open-asset (text decode path).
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

    private static Dictionary<string, object?> Ref(
        long snapshotId, int nodeId, Dictionary<string, object?>? rest = null)
    {
        var arguments = rest ?? new Dictionary<string, object?>();
        arguments["target"] = new { snapshotId, nodeId };
        return arguments;
    }

}
