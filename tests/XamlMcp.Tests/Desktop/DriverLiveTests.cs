using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using XamlMcp.Protocol;
using XamlMcp.Tests.Mcp;
using Xunit;

namespace XamlMcp.Tests.Desktop;

/// <summary>
/// M11 T7 exit criterion: a real MCP client drives the out-of-process driver end to end -
/// server started with --enable-driver, a real TestHost window (not headless, native dialogs
/// need a real desktop), a real Win32 save dialog. Opt-in via <see cref="DesktopFactAttribute"/>
/// because it pops visible windows/dialogs and needs an interactive session.
/// </summary>
[Trait("Category", "Desktop")]
public sealed class DriverLiveTests : IDisposable
{
    /// <summary>Base 15 tools plus the 4 driver tools gated by --enable-driver.</summary>
    private static readonly string[] ExpectedTools =
    [
        "list-apps", "attach", "tree", "search", "ancestors", "props", "set-prop",
        "styles", "resources", "pseudo-class", "screenshot", "input", "action",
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
            //    may complete normally or report outcome-indeterminate (spike F7) - either is
            //    fine, dialog-wait is the real assertion.
            await client.CallToolAsync("input", new Dictionary<string, object?>
            {
                ["kind"] = "click",
                ["snapshotId"] = snapshotId,
                ["nodeId"] = saveDialogButtonId,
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

    // Folder mode is a distinct dialog template (edit aid 1152, not 1001/1148) — the DedupAI
    // verify caught the adapter rejecting it, so folder pickers get their own live choreography.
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
                ["snapshotId"] = snapshotId,
                ["nodeId"] = folderDialogButtonId,
                ["settleMs"] = 0,
            });

            var wait = JsonDocument.Parse(
                await CallText(client, "dialog-wait", new() { ["timeoutMs"] = 15000 })).RootElement;
            var dialogRef = ReadRef(wait);
            Assert.False(string.IsNullOrEmpty(dialogRef));

            // The regression the DedupAI verify caught: the folder edit must be recognized.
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
            Assert.Equal("folder-live", await File.ReadAllTextAsync(markerPath));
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
