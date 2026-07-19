using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Xunit;

namespace XamlMcp.WinUI.Tests.Live;

internal sealed class WinUiSampleFactAttribute : FactAttribute
{
    public WinUiSampleFactAttribute()
    {
#if !DEBUG
        Skip = "WinUiSampleApp attaches XamlMcp only in Debug builds.";
#endif
    }
}

public sealed class WinUiSampleAgentDiagnostics
{
    [WinUiSampleFact]
    public async Task Sample_Should_Authenticate_A_Direct_Agent_Connection()
    {
        await using var host = await WinUiProcessFixture.StartSampleAsync(connect: true);

        var capabilities = await host.CallResultAsync("getCapabilities");

        Assert.Equal("winui", capabilities.GetProperty("frameworkId").GetString());
    }
}

[Collection(WinUiSampleMcpFixture.CollectionName)]
public sealed class LiveWinUiSampleTests(WinUiSampleMcpFixture fixture)
{
    [WinUiSampleFact]
    public async Task Sample_Should_Attach_Through_The_Real_Mcp_Server()
    {
        var apps = await LiveWinUiMcpTests.CallText(fixture.Client, "list-apps");

        Assert.Contains(
            $"\"pid\":{fixture.ProcessId}",
            apps.Replace(" ", "", StringComparison.Ordinal),
            StringComparison.Ordinal);
        var tree = await fixture.TreeAsync();
        Assert.Contains("counterText", tree.ToString(), StringComparison.Ordinal);
        Assert.True(
            await WaitForOffScreenAsync(fixture.ProcessId),
            "The --hidden sample window remained on-screen.");
    }

    [WinUiSampleFact]
    public async Task Gallery_Should_Expose_Inspection_Style_And_Resource_Targets()
    {
        string[] required =
        [
            "incrementButton", "counterText", "editableText", "disabledButton", "commandButton", "commandStatus",
            "sampleToggle", "triStateToggle", "modeSwitch", "rangeSlider", "quantityBox",
            "choiceCombo", "singleList", "singleAlpha", "multiList", "multiRed", "multiBlue",
            "detailsExpander", "folderTree",
            "notesText", "suggestText", "editableCombo", "resourceScope", "styledStatus",
            "renderProbe", "sampleScroll", "scrollTail",
        ];
        HashSet<string?> names = [];
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        do
        {
            var tree = await fixture.TreeAsync();
            names = NamedNodes(tree).Select(node => node.GetProperty("name").GetString()).ToHashSet();
            if (required.All(names.Contains)) { break; }
            await Task.Delay(50);
        } while (DateTime.UtcNow < deadline);
        foreach (var name in required)
        {
            Assert.True(
                names.Contains(name),
                $"Missing sample node: {name}. Present names: {string.Join(", ", names.Order())}");
        }

        Assert.Contains("counterText", await Call("search", new() { ["name"] = "counterText" }),
            StringComparison.Ordinal);
        Assert.Contains("NumberBox", await Call("search", new() { ["type"] = "NumberBox" }),
            StringComparison.Ordinal);
        Assert.Contains("Search a country", await Call("search", new() { ["text"] = "Search a country" }),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Documents", await Call("search", new() { ["text"] = "Documents" }),
            StringComparison.Ordinal);
        Assert.Contains("Reports", await Call("search", new() { ["text"] = "Reports" }),
            StringComparison.Ordinal);

        var counter = await FindAsync("counterText");
        Assert.Contains("ancestors", await Call("ancestors", Ref(counter)), StringComparison.Ordinal);
        Assert.Contains("\"name\":\"Text\"",
            (await Call("props", Ref(counter, new() { ["filter"] = "Text" }))).Replace(" ", ""),
            StringComparison.Ordinal);

        var status = await FindAsync("styledStatus");
        Assert.Contains("degraded", await Call("styles", Ref(status)), StringComparison.OrdinalIgnoreCase);

        var resourceScope = await FindAsync("resourceScope");
        var resources = await Call("resources", Ref(resourceScope));
        foreach (var key in new[] { "LocalAccentBrush", "WindowAccentBrush", "MergedAccentBrush", "AppAccentBrush" })
        {
            Assert.Contains(key, resources, StringComparison.Ordinal);
        }
    }

    private Task<string> Call(string tool, Dictionary<string, object?>? arguments = null)
        => LiveWinUiMcpTests.CallText(fixture.Client, tool, arguments);

    private async Task<NodeTarget> FindAsync(string name)
    {
        using var document = JsonDocument.Parse(await Call("search", new() { ["name"] = name }));
        var root = document.RootElement;
        var match = Assert.Single(root.GetProperty("matches").EnumerateArray());
        return new NodeTarget(root.GetProperty("snapshotId").GetInt64(), match.GetProperty("nodeId").GetInt32());
    }

    private static Dictionary<string, object?> Ref(
        NodeTarget target,
        Dictionary<string, object?>? arguments = null)
    {
        arguments ??= [];
        arguments["snapshotId"] = target.SnapshotId;
        arguments["nodeId"] = target.NodeId;
        return arguments;
    }

    private static IEnumerable<JsonElement> NamedNodes(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("name", out var name) && !string.IsNullOrEmpty(name.GetString()))
            {
                yield return element;
            }
            foreach (var property in element.EnumerateObject())
            {
                foreach (var node in NamedNodes(property.Value))
                {
                    yield return node;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in element.EnumerateArray())
            {
                foreach (var node in NamedNodes(child))
                {
                    yield return node;
                }
            }
        }
    }

    private sealed record NodeTarget(long SnapshotId, int NodeId);

    private static async Task<bool> WaitForOffScreenAsync(int processId)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            using var process = Process.GetProcessById(processId);
            process.Refresh();
            if (process.MainWindowHandle != IntPtr.Zero
                && GetWindowRect(process.MainWindowHandle, out var bounds)
                && bounds.Left <= -30_000)
            {
                return true;
            }
            await Task.Delay(50);
        }
        return false;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out WindowBounds bounds);

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowBounds
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
