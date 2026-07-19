using System.Text.Json;
using ModelContextProtocol.Client;
using Xunit;
using static XamlMcp.Maui.Tests.Live.LiveMauiMcpTests;

namespace XamlMcp.Maui.Tests.Live;

[Trait("Category", "Desktop")]
[Collection(MauiLiveCollection.Name)]
public sealed class LiveMauiWindowsDriverTests
{
    [MauiDesktopFact]
    public async Task Driver_Should_Control_The_Maui_Window_And_Cancel_Its_File_Dialog()
    {
        await using var host = await MauiProcessFixture.StartAsync(connect: false);
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "xamlmcp-maui-driver-live",
            Command = "dotnet",
            Arguments = [MauiProcessFixture.ServerOutputPath(), "--enable-driver"],
            EnvironmentVariables = new Dictionary<string, string?>
            {
                ["XAML_MCP_DIR"] = host.DiscoveryDirectory,
            },
        });
        await using var client = await McpClient.CreateAsync(transport);
        await CallText(client, "attach", new() { ["pid"] = host.Process.Id });

        var windows = JsonDocument.Parse(await CallText(client, "window-list"))
            .RootElement.Clone();
        var window = windows.EnumerateArray().First();
        var windowRef = window.GetProperty("windowRef").GetString()!;
        Assert.Equal("ok", JsonDocument.Parse(await CallText(client, "window-act", new()
        {
            ["windowRef"] = windowRef,
            ["action"] = "activate",
        })).RootElement.GetProperty("state").GetString());
        Assert.Equal("ok", JsonDocument.Parse(await CallText(client, "window-act", new()
        {
            ["windowRef"] = windowRef,
            ["action"] = "move",
            ["x"] = window.GetProperty("x").GetInt32() + 8,
            ["y"] = window.GetProperty("y").GetInt32() + 8,
        })).RootElement.GetProperty("state").GetString());

        var tree = JsonDocument.Parse(await CallText(
            client, "tree", new() { ["scope"] = "logical" })).RootElement.Clone();
        var snapshot = tree.GetProperty("snapshotId").GetInt64();
        var dialogButton = LiveMauiAgentTests.RequireNodeId(tree, "nativeDialogButton");
        await CallText(client, "action", Ref(snapshot, dialogButton, new()
        {
            ["pattern"] = "invoke",
            ["observe"] = false,
        }));

        var wait = JsonDocument.Parse(await CallText(client, "dialog-wait", new()
        {
            ["timeoutMs"] = 15_000,
        })).RootElement.Clone();
        Assert.Equal("fileDialog",
            wait.GetProperty("description").GetProperty("kind").GetString());
        Assert.True(wait.GetProperty("description").GetProperty("hasFileNameEdit").GetBoolean());
        var dialogRef = wait.GetProperty("dialogRef").GetString()!;
        var cancelled = await client.CallToolAsync("dialog-act", new Dictionary<string, object?>
        {
            ["dialogRef"] = dialogRef,
            ["action"] = "cancel",
        });
        Assert.False(cancelled.IsError == true, Text(cancelled));
    }
}
