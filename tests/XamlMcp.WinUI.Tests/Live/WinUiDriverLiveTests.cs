using System.Text.Json;
using ModelContextProtocol.Client;
using Xunit;
using static XamlMcp.WinUI.Tests.Live.LiveWinUiMcpTests;

namespace XamlMcp.WinUI.Tests.Live;

[Trait("Category", "Desktop")]
[Collection(LiveWinUiCollection.Name)]
public sealed class WinUiDriverLiveTests
{
    [WinUiDesktopFact(requiresDebugSample: true)]
    public async Task Driver_Should_Control_The_WinUi_Window_And_Cancel_Its_Native_Dialog()
    {
        await using var host = await WinUiProcessFixture.StartSampleAsync(hidden: false);
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "xamlmcp-winui-driver-live",
            Command = "dotnet",
            Arguments = [WinUiProcessFixture.ServerOutputPath(), "--enable-driver"],
            EnvironmentVariables = new Dictionary<string, string?>
            {
                ["XAML_MCP_DIR"] = host.DiscoveryDirectory,
            },
        });
        await using var client = await McpClient.CreateAsync(transport);

        var tools = await client.ListToolsAsync();
        foreach (var name in new[] { "window-list", "window-act", "dialog-wait", "dialog-act" })
        {
            Assert.Contains(tools, tool => tool.Name == name);
        }
        await CallText(client, "attach", new() { ["pid"] = host.Process.Id });

        JsonElement window = default;
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        do
        {
            var windows = JsonDocument.Parse(await CallText(client, "window-list")).RootElement;
            window = windows.EnumerateArray().FirstOrDefault(candidate =>
                candidate.GetProperty("title").GetString() == "XamlMcp WinUI Sample");
            if (window.ValueKind != JsonValueKind.Undefined) break;
            await Task.Delay(100);
        } while (DateTime.UtcNow < deadline);
        Assert.NotEqual(JsonValueKind.Undefined, window.ValueKind);
        Assert.True(window.GetProperty("canMove").GetBoolean());
        Assert.True(window.GetProperty("canResize").GetBoolean());
        var windowRef = window.GetProperty("windowRef").GetString()!;

        Assert.Equal("ok", JsonDocument.Parse(await CallText(client, "window-act", new()
        {
            ["windowRef"] = windowRef, ["action"] = "activate",
        })).RootElement.GetProperty("state").GetString());
        var targetX = window.GetProperty("x").GetInt32() + 10;
        var targetY = window.GetProperty("y").GetInt32() + 10;
        var moved = JsonDocument.Parse(await CallText(client, "window-act", new()
        {
            ["windowRef"] = windowRef, ["action"] = "move",
            ["x"] = targetX,
            ["y"] = targetY,
        })).RootElement;
        Assert.Equal("ok", moved.GetProperty("state").GetString());
        Assert.InRange(moved.GetProperty("x").GetInt32(), targetX - 2, targetX + 2);
        Assert.InRange(moved.GetProperty("y").GetInt32(), targetY - 2, targetY + 2);
        var resized = JsonDocument.Parse(await CallText(client, "window-act", new()
        {
            ["windowRef"] = windowRef, ["action"] = "resize",
            ["width"] = 620, ["height"] = 680,
        })).RootElement;
        Assert.Equal("ok", resized.GetProperty("state").GetString());
        Assert.InRange(resized.GetProperty("width").GetInt32(), 600, 640);
        Assert.InRange(resized.GetProperty("height").GetInt32(), 660, 700);

        var tree = JsonDocument.Parse(await CallText(client, "tree")).RootElement.Clone();
        var snapshotId = tree.GetProperty("snapshotId").GetInt64();
        var baselineButton = FindNodeId(tree, "incrementButton")
            ?? throw new InvalidOperationException("incrementButton was not found.");
        await CallText(client, "action", Ref(snapshotId, baselineButton, new()
        {
            ["pattern"] = "invoke", ["settleMs"] = 0,
        }));

        var dialogTree = JsonDocument.Parse(await CallText(client, "tree")).RootElement.Clone();
        var dialogSnapshotId = dialogTree.GetProperty("snapshotId").GetInt64();
        var openDialogButton = FindNodeId(dialogTree, "openDialogButton")
            ?? throw new InvalidOperationException("openDialogButton was not found.");
        var openDialog = CallText(client, "action", Ref(dialogSnapshotId, openDialogButton, new()
        {
            ["pattern"] = "invoke", ["observe"] = false, ["settleMs"] = 0,
        }));
        var wait = JsonDocument.Parse(await CallText(client, "dialog-wait", new()
        {
            ["timeoutMs"] = 15_000,
        })).RootElement.Clone();
        var dialogRef = wait.GetProperty("dialogRef").GetString()!;
        var description = wait.GetProperty("description");
        Assert.Equal("fileDialog", description.GetProperty("kind").GetString());
        Assert.True(description.GetProperty("hasFileNameEdit").GetBoolean());
        Assert.False(description.TryGetProperty("value", out _));

        var cancelArguments = new Dictionary<string, object?>
        {
            ["dialogRef"] = dialogRef, ["action"] = "cancel",
        };
        var cancelled = await client.CallToolAsync("dialog-act", cancelArguments);
        Assert.NotEqual(true, cancelled.IsError);
        _ = await openDialog;

        var staleDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        var staleObserved = false;
        while (DateTime.UtcNow < staleDeadline)
        {
            var probe = await client.CallToolAsync("dialog-act", cancelArguments);
            if (probe.IsError == true && Text(probe).Contains("stale-dialog", StringComparison.Ordinal))
            {
                staleObserved = true;
                break;
            }
            await Task.Delay(100);
        }
        if (!staleObserved)
        {
            var stale = await client.CallToolAsync("dialog-act", cancelArguments);
            Assert.True(stale.IsError == true);
            Assert.Contains("stale-dialog", Text(stale), StringComparison.Ordinal);
        }

        var closed = JsonDocument.Parse(await CallText(client, "window-act", new()
        {
            ["windowRef"] = windowRef, ["action"] = "close", ["confirm"] = true,
        })).RootElement;
        Assert.Contains(closed.GetProperty("state").GetString(),
            new[] { "closed", "target-exited" });
    }

    private static int? FindNodeId(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("name", out var nodeName) && nodeName.GetString() == name
                && element.TryGetProperty("nodeId", out var nodeId)) return nodeId.GetInt32();
            foreach (var property in element.EnumerateObject())
            {
                if (FindNodeId(property.Value, name) is { } found) return found;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in element.EnumerateArray())
            {
                if (FindNodeId(child, name) is { } found) return found;
            }
        }
        return null;
    }
}
