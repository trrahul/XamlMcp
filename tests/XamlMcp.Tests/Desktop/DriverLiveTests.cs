using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using XamlMcp.Protocol;
using XamlMcp.Tests.Mcp;
using Xunit;
using static XamlMcp.Tests.Mcp.LiveMcpSupport;

namespace XamlMcp.Tests.Desktop;

/// <summary>
/// A real MCP client drives the out-of-process driver end to end: server started with
/// --enable-driver, a real TestHost window (not headless - native dialogs need a real desktop),
/// and a real Win32 save dialog. Opt-in via <see cref="DesktopFactAttribute"/> because it pops
/// visible windows/dialogs and needs an interactive session.
/// </summary>
[Trait("Category", "Desktop")]
public sealed class DriverLiveTests : IDisposable
{
    /// <summary>Base 21 tools plus the 4 driver tools gated by --enable-driver.</summary>
    private static readonly string[] ExpectedTools =
    [
        "list-apps", "attach", "detach", "tree", "search", "ancestors", "props", "set-prop",
        "styles", "bindings", "failures", "resources", "pseudo-class", "pseudo-classes", "screenshot", "wait-for", "hit-test", "input", "action",
        "assets", "open-asset",
        "dialog-wait", "dialog-act", "window-list", "window-act",
    ];

    private readonly TempDiscoveryDirectory _discovery = new();
    private readonly string _fileRoot =
        Path.Combine(Path.GetTempPath(), "xamlmcp-driver-live-" + Guid.NewGuid().ToString("N"));

    public DriverLiveTests() => Directory.CreateDirectory(_fileRoot);

    public void Dispose()
    {
        _discovery.Dispose();
        try
        {
            Directory.Delete(_fileRoot, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }

    [DesktopFact]
    public async Task The_Driver_Should_Complete_The_Save_Dialog_Choreography()
    {
        var repoRoot = LocateRepoRoot();
        var testHostDll = BuildOutputPath(repoRoot, "tests", "TestHost", "TestHost.dll");
        var serverDll = BuildOutputPath(repoRoot, "src", "XamlMcp.Server", "XamlMcp.Server.dll");

        var startInfo = new ProcessStartInfo("dotnet", $"\"{testHostDll}\"")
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
            var discoveryPath = Path.Combine(_discovery.Path, $"{testHost.Id}.json");
            await PollForFileAsync(discoveryPath, TimeSpan.FromSeconds(15));

            var transport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Name = "xamlmcp-driver-live",
                Command = "dotnet",
                Arguments = [serverDll, "--enable-driver", "--driver-file-roots", _fileRoot],
                EnvironmentVariables = new Dictionary<string, string?>
                {
                    ["XAML_MCP_DIR"] = _discovery.Path,
                },
                StandardErrorLines = line => Console.Error.WriteLine("[server] " + line),
            });

            await using var client = await McpClient.CreateAsync(transport);

            // 1. The driver tools are advertised alongside the base 15 when --enable-driver ran.
            var tools = await client.ListToolsAsync();
            Assert.Equal(
                ExpectedTools.OrderBy(n => n, StringComparer.Ordinal),
                tools.Select(t => t.Name).OrderBy(n => n, StringComparer.Ordinal));

            await CallText(client, "attach", new() { ["pid"] = testHost.Id });

            var search = await CallText(client, "search", new() { ["name"] = "saveDialogButton" });
            Assert.Contains("saveDialogButton", search, StringComparison.Ordinal);

            var tree = JsonDocument.Parse(await CallText(client, "tree")).RootElement;
            var snapshotId = tree.GetProperty("snapshotId").GetInt64();
            var saveDialogButtonId = RequireNodeId(tree, "saveDialogButton");

            // 2. Click opens a NATIVE save dialog behind an awaited SaveFilePickerAsync; the RPC
            //    may complete normally or report outcome-indeterminate - either is fine,
            //    dialog-wait is the real assertion.
            await client.CallToolAsync("input", new Dictionary<string, object?>
            {
                ["kind"] = "click",
                ["target"] = new { snapshotId, nodeId = saveDialogButtonId },
                ["settleMs"] = 0,
            });

            var wait = JsonDocument.Parse(
                await CallText(client, "dialog-wait", new() { ["timeoutMs"] = 15000 })).RootElement;
            var dialogRef = ReadRef(wait);
            Assert.False(string.IsNullOrEmpty(dialogRef));
            if (TryReadDialogKind(wait, out var kind))
            {
                Assert.Contains("file", kind, StringComparison.OrdinalIgnoreCase);
            }

            // 3. Negative FIRST, before the dialog session is spent on the valid path: a path
            //    outside --driver-file-roots is a typed path-not-allowed error, not a silent no-op.
            var evilPath = Path.Combine(@"C:\Windows", "xamlmcp-evil.txt");
            var rejected = await client.CallToolAsync("dialog-act", new Dictionary<string, object?>
            {
                ["dialogRef"] = dialogRef,
                ["action"] = "set-file-name",
                ["path"] = evilPath,
            });
            Assert.True(rejected.IsError == true);
            var rejectedText = rejected.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text ?? "";
            Assert.Contains("path-not-allowed", rejectedText, StringComparison.Ordinal);

            // 4. The valid path, then accept - closing the dialog and resuming the awaited picker.
            var targetPath = Path.Combine(_fileRoot, "xamlmcp-live.txt");
            await CallText(client, "dialog-act", new()
            {
                ["dialogRef"] = dialogRef,
                ["action"] = "set-file-name",
                ["path"] = targetPath,
            });
            await CallText(client, "dialog-act", new()
            {
                ["dialogRef"] = dialogRef,
                ["action"] = "accept",
            });

            await PollForFileAsync(targetPath, TimeSpan.FromSeconds(10));
            var content = await File.ReadAllTextAsync(targetPath);
            Assert.Equal("driver-live", content);

            // 5. window-list / window-act smoke: TestHost's own window is discoverable and
            //    activate is a non-destructive act (close is deliberately out of scope here).
            var windows = JsonDocument.Parse(await CallText(client, "window-list")).RootElement;
            Assert.Equal(JsonValueKind.Array, windows.ValueKind);
            var testHostWindow = windows.EnumerateArray()
                .FirstOrDefault(w => w.TryGetProperty("title", out var title)
                    && title.GetString() == "TestHost");
            Assert.NotEqual(JsonValueKind.Undefined, testHostWindow.ValueKind);
            var windowRef = ReadRef(testHostWindow);
            Assert.False(string.IsNullOrEmpty(windowRef));

            await CallText(client, "window-act", new()
            {
                ["windowRef"] = windowRef,
                ["action"] = "activate",
            });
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

    // Folder mode is a distinct dialog template (edit aid 1152, not 1001/1148), so folder
    // pickers get their own live choreography.
    [DesktopFact]
    public async Task The_Driver_Should_Complete_The_Folder_Picker_Choreography()
    {
        var repoRoot = LocateRepoRoot();
        var testHostDll = BuildOutputPath(repoRoot, "tests", "TestHost", "TestHost.dll");
        var serverDll = BuildOutputPath(repoRoot, "src", "XamlMcp.Server", "XamlMcp.Server.dll");
        var pickedFolder = Path.Combine(_fileRoot, "picked");
        Directory.CreateDirectory(pickedFolder);

        var startInfo = new ProcessStartInfo("dotnet", $"\"{testHostDll}\"")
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
            var discoveryPath = Path.Combine(_discovery.Path, $"{testHost.Id}.json");
            await PollForFileAsync(discoveryPath, TimeSpan.FromSeconds(15));

            var transport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Name = "xamlmcp-driver-live-folder",
                Command = "dotnet",
                Arguments = [serverDll, "--enable-driver", "--driver-file-roots", _fileRoot],
                EnvironmentVariables = new Dictionary<string, string?>
                {
                    ["XAML_MCP_DIR"] = _discovery.Path,
                },
                StandardErrorLines = line => Console.Error.WriteLine("[server] " + line),
            });

            await using var client = await McpClient.CreateAsync(transport);
            await CallText(client, "attach", new() { ["pid"] = testHost.Id });

            var tree = JsonDocument.Parse(await CallText(client, "tree")).RootElement;
            var snapshotId = tree.GetProperty("snapshotId").GetInt64();
            var folderDialogButtonId = RequireNodeId(tree, "folderDialogButton");

            await client.CallToolAsync("input", new Dictionary<string, object?>
            {
                ["kind"] = "click",
                ["target"] = new { snapshotId, nodeId = folderDialogButtonId },
                ["settleMs"] = 0,
            });

            var wait = JsonDocument.Parse(
                await CallText(client, "dialog-wait", new() { ["timeoutMs"] = 15000 })).RootElement;
            var dialogRef = ReadRef(wait);
            Assert.False(string.IsNullOrEmpty(dialogRef));

            Assert.True(
                wait.GetProperty("description").GetProperty("hasFileNameEdit").GetBoolean(),
                "The folder picker's edit (aid 1152) was not recognized as a file-name edit.");

            await CallText(client, "dialog-act", new()
            {
                ["dialogRef"] = dialogRef,
                ["action"] = "set-file-name",
                ["path"] = pickedFolder,
            });
            await CallText(client, "dialog-act", new()
            {
                ["dialogRef"] = dialogRef,
                ["action"] = "accept",
            });

            var markerPath = Path.Combine(pickedFolder, "folder-live.txt");
            await PollForFileAsync(markerPath, TimeSpan.FromSeconds(10));
            Assert.Equal(
                "folder-live",
                await ReadAllTextWhenReadyAsync(markerPath, TimeSpan.FromSeconds(10)));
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

    /// <summary>Reads the driver's opaque ref, whichever of "dialogRef"/"windowRef"/"ref" it used.</summary>
    private static string ReadRef(JsonElement element)
    {
        foreach (var name in new[] { "dialogRef", "windowRef", "ref" })
        {
            if (element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString() ?? "";
            }
        }

        return "";
    }

    private static bool TryReadDialogKind(JsonElement waitResult, out string kind)
    {
        if (waitResult.TryGetProperty("description", out var description) &&
            description.TryGetProperty("kind", out var kindElement))
        {
            // DialogKind serializes as a bare enum today (no string converter); accept either
            // shape rather than pinning the wire format here.
            kind = kindElement.ValueKind switch
            {
                JsonValueKind.String => kindElement.GetString() ?? "",
                JsonValueKind.Number when kindElement.GetInt32() == 0 => "fileDialog",
                _ => "",
            };
            return kind.Length > 0;
        }

        kind = "";
        return false;
    }

    private static async Task<string> ReadAllTextWhenReadyAsync(string path, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        IOException? lastError = null;
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                return await File.ReadAllTextAsync(path);
            }
            catch (IOException exception)
            {
                lastError = exception;
                await Task.Delay(50);
            }
        }
        throw new TimeoutException($"File '{path}' did not become readable.", lastError);
    }

}
