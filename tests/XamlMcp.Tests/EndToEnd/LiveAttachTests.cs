using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using XamlMcp.Protocol;
using XamlMcp.Protocol.Framing;
using Xunit;

namespace XamlMcp.Tests.EndToEnd;

/// <summary>
/// The one true end-to-end check (design §11): a real, separate <c>dotnet TestHost.dll --headless</c>
/// process attaches via <c>AttachXamlMcp</c>, writes its discovery file, and a real named-pipe
/// client authenticates and walks the tree — no in-process shortcuts anywhere in this path.
/// </summary>
public class LiveAttachTests : IDisposable
{
    private readonly string _discoveryDir =
        Path.Combine(Path.GetTempPath(), "aai-live-tests", Path.GetRandomFileName());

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
    public async Task A_Real_Client_Should_Attach_To_TestHost_And_Walk_The_Tree()
    {
        Directory.CreateDirectory(_discoveryDir);
        var testHostDll = LocateTestHostDll();

        var startInfo = new ProcessStartInfo("dotnet", $"\"{testHostDll}\" --headless")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.Environment["XAML_MCP"] = "1";
        startInfo.Environment["XAML_MCP_DIR"] = _discoveryDir;

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Failed to start the TestHost process.");
        try
        {
            var instance = await PollForDiscoveryAsync(_discoveryDir, process.Id, TimeSpan.FromSeconds(15));

            using var client = new NamedPipeClientStream(
                ".", instance.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await client.ConnectAsync(15_000);

            var auth = await CallAsync(client, "authenticate", new { token = instance.Token }, 1);
            Assert.True(auth!.Value.TryGetProperty("result", out _));

            var tree = await CallAsync(client, "getTree", new { }, 2);
            var result = tree!.Value.GetProperty("result");

            Assert.True(ContainsNodeNamed(result, "incrementButton"));

            // M4 verify gate: a real mutation round-trip over the pipe - set counterText.Text
            // via setProp, read it back via getProps.
            var snapshotId = result.GetProperty("snapshotId").GetInt64();
            var counterTextId = FindNodeIdByName(result, "counterText")
                ?? throw new InvalidOperationException("counterText not found in the tree response.");
            var nodeRef = new { snapshotId, nodeId = counterTextId };

            var set = await CallAsync(client, "setProp", new
            {
                @ref = nodeRef,
                owner = "TextBlock",
                name = "Text",
                value = new { kind = "string", text = "live-e2e" },
            }, 3);
            Assert.Equal(
                "live-e2e",
                set!.Value.GetProperty("result").GetProperty("effectiveValue").GetProperty("text").GetString());

            var props = await CallAsync(client, "getProps", new { @ref = nodeRef, filter = "Text" }, 4);
            var textRow = props!.Value.GetProperty("result").GetProperty("properties").EnumerateArray()
                .Single(row => row.GetProperty("name").GetString() == "Text"
                               && row.GetProperty("ownerType").GetString() == "TextBlock");
            Assert.Equal("live-e2e", textRow.GetProperty("value").GetProperty("text").GetString());
            Assert.Equal("LocalValue", textRow.GetProperty("priority").GetString());

            // M5 verify gate: a real screenshot over the pipe - PNG signature and nonzero pixel
            // dimensions rendered by the TestHost process (Skia headless drawing).
            var shot = await CallAsync(client, "screenshot", new { }, 5);
            var shotResult = shot!.Value.GetProperty("result");
            Assert.Equal("png", shotResult.GetProperty("format").GetString());
            Assert.True(shotResult.GetProperty("pixelWidth").GetInt32() > 0);
            Assert.True(shotResult.GetProperty("pixelHeight").GetInt32() > 0);
            var png = shotResult.GetProperty("data").GetBytesFromBase64();
            Assert.True(png.Length > 8);
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png[..4]);

            // M6 verify gate (1/3): a real mechanism-A click over the pipe - incrementButton's
            // handler writes the incremented counter into counterText. The original snapshot
            // stays valid: input/action take no new snapshots in M6.
            var incrementButtonId = FindNodeIdByName(result, "incrementButton")
                ?? throw new InvalidOperationException("incrementButton not found in the tree response.");
            var click = await CallAsync(client, "input", new
            {
                @ref = new { snapshotId, nodeId = incrementButtonId },
                kind = "click",
            }, 6);
            Assert.Equal("routed", click!.Value.GetProperty("result").GetProperty("mechanism").GetString());

            var counterProps = await CallAsync(client, "getProps", new { @ref = nodeRef, filter = "Text" }, 7);
            var counterRow = counterProps!.Value.GetProperty("result").GetProperty("properties").EnumerateArray()
                .Single(row => row.GetProperty("name").GetString() == "Text"
                               && row.GetProperty("ownerType").GetString() == "TextBlock");
            Assert.Equal("1", counterRow.GetProperty("value").GetProperty("text").GetString());

            // M6 verify gate (2/3): a real mechanism-C command invocation over the pipe -
            // commandButton's bound command writes "ran:<parameter>" into commandStatus.
            var commandButtonId = FindNodeIdByName(result, "commandButton")
                ?? throw new InvalidOperationException("commandButton not found in the tree response.");
            var action = await CallAsync(client, "invokeAction", new
            {
                @ref = new { snapshotId, nodeId = commandButtonId },
                pattern = "command",
            }, 8);
            Assert.True(action!.Value.TryGetProperty("result", out _));

            var commandStatusId = FindNodeIdByName(result, "commandStatus")
                ?? throw new InvalidOperationException("commandStatus not found in the tree response.");
            var statusProps = await CallAsync(client, "getProps", new
            {
                @ref = new { snapshotId, nodeId = commandStatusId },
                filter = "Text",
            }, 9);
            var statusRow = statusProps!.Value.GetProperty("result").GetProperty("properties").EnumerateArray()
                .Single(row => row.GetProperty("name").GetString() == "Text"
                               && row.GetProperty("ownerType").GetString() == "TextBlock");
            Assert.Equal("ran:42", statusRow.GetProperty("value").GetProperty("text").GetString());

            // M6 verify gate (3/3): assets round-trip over the pipe - the embedded TestHost
            // asset enumerates and reads back byte-exact.
            const string assetUri = "avares://TestHost/Assets/sample.txt";
            var assets = await CallAsync(client, "getAssets", new { }, 10);
            Assert.Contains(assetUri, assets!.Value.GetProperty("result").GetProperty("assets")
                .EnumerateArray().Select(entry => entry.GetString()));

            var asset = await CallAsync(client, "openAsset", new { uri = assetUri }, 11);
            var assetResult = asset!.Value.GetProperty("result");
            Assert.Equal("text/plain", assetResult.GetProperty("contentType").GetString());
            Assert.Equal(
                "xamlmcp-test-asset",
                System.Text.Encoding.UTF8.GetString(assetResult.GetProperty("data").GetBytesFromBase64()));

            // M7 verify gate (1/2): an OBSERVED click over the pipe - the digest reports
            // counterText's text transition ("1" -> "2": the M6 block above already clicked
            // incrementButton once).
            var observedClick = await CallAsync(client, "input", new
            {
                @ref = new { snapshotId, nodeId = incrementButtonId },
                kind = "click",
                observe = new { settleMs = 100 },
            }, 12);
            var digest = observedClick!.Value.GetProperty("result").GetProperty("digest");
            Assert.Contains(
                digest.GetProperty("propertyChanges").EnumerateArray(),
                change => change.GetProperty("node").GetProperty("name").GetString() == "counterText"
                          && change.GetProperty("property").GetString() == "text"
                          && change.GetProperty("newValue").GetString() == "2");
            Assert.Equal(100, digest.GetProperty("settleMs").GetInt32());

            // M7 verify gate (2/2): an observed click that opens a flyout - the popup journal
            // reports popup-opened in the same tool result.
            var flyoutButtonId = FindNodeIdByName(result, "flyoutButton")
                ?? throw new InvalidOperationException("flyoutButton not found in the tree response.");
            var observedFlyout = await CallAsync(client, "input", new
            {
                @ref = new { snapshotId, nodeId = flyoutButtonId },
                kind = "click",
                observe = new { settleMs = 100 },
            }, 13);
            var flyoutDigest = observedFlyout!.Value.GetProperty("result").GetProperty("digest");
            Assert.Contains(
                flyoutDigest.GetProperty("topLevelChanges").EnumerateArray(),
                change => change.GetProperty("kind").GetString() == "popup-opened");
        }
        finally
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Already exited.
            }
        }
    }

    private static async Task<DiscoveryInstanceDto> PollForDiscoveryAsync(
        string discoveryDir, int pid, TimeSpan timeout)
    {
        var path = Path.Combine(discoveryDir, $"{pid}.json");
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(path))
            {
                try
                {
                    // The version-guarded read path (amendment A1): the live loop proves the
                    // real SchemaVersion round-trip, not just raw DTO deserialization.
                    if (DiscoveryReader.TryRead(await File.ReadAllTextAsync(path)) is { } instance)
                    {
                        return instance;
                    }
                }
                catch (IOException)
                {
                    // Writer may still be mid-write; retry.
                }
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"Discovery file '{path}' did not appear within {timeout}.");
    }

    private static async Task<JsonElement?> CallAsync(Stream stream, string method, object? @params, int id)
    {
        var request = new { jsonrpc = "2.0", id, method, @params };
        await new FrameWriter(stream).WriteFrameAsync(
            JsonSerializer.SerializeToUtf8Bytes(request, InspectorJson.Options));
        var frame = await new FrameReader(stream, () => 4 * 1024 * 1024).ReadFrameAsync();
        return frame is null ? null : JsonSerializer.Deserialize<JsonElement>(frame);
    }

    /// <summary>Finds the nodeId of the first tree node whose name matches, walking the JSON.</summary>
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

    private static bool ContainsNodeNamed(JsonElement node, string name)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            if (node.TryGetProperty("name", out var nameProp) &&
                nameProp.ValueKind == JsonValueKind.String &&
                nameProp.GetString() == name)
            {
                return true;
            }

            foreach (var property in node.EnumerateObject())
            {
                if (ContainsNodeNamed(property.Value, name))
                {
                    return true;
                }
            }
        }
        else if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in node.EnumerateArray())
            {
                if (ContainsNodeNamed(item, name))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Walks up from <see cref="AppContext.BaseDirectory"/> to the repo root (marked by
    /// <c>XamlMcp.slnx</c>), then down to the TestHost build output. Locating it this
    /// way (rather than a project reference alone) keeps the path correct across configurations.
    /// </summary>
    private static string LocateTestHostDll()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "XamlMcp.slnx")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new InvalidOperationException(
                "Could not locate the repo root (XamlMcp.slnx) above " + AppContext.BaseDirectory);
        }

#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif

        return Path.Combine(
            directory.FullName, "tests", "TestHost", "bin", configuration, "net10.0", "TestHost.dll");
    }
}
