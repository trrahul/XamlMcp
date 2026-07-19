using System.Text.Json;
using Microsoft.UI.Xaml;
using XamlMcp.Agent.Hosting;
using Xunit;

namespace XamlMcp.WinUI.Tests.Attach;

public sealed class WinUiXamlMcpSessionTests
{
    private static WinUiDispatcherFixture Fixture => WinUiDispatcherFixture.Shared;

    [Fact]
    public async Task Attach_Should_Return_One_Live_Process_Session_Per_Dispatcher()
    {
        var sessions = await Fixture.InvokeAsync(_ =>
        {
            var first = WinUiXamlMcp.Attach();
            var second = WinUiXamlMcp.Attach();
            return (first, second);
        });

        Assert.Same(sessions.first, sessions.second);
        await sessions.first.DisposeAsync();

        var replacement = await Fixture.InvokeAsync(_ => WinUiXamlMcp.Attach());
        Assert.NotSame(sessions.first, replacement);
        await replacement.DisposeAsync();
    }

    [Fact]
    public async Task Registering_The_First_Live_Window_Should_Start_And_Stop_Real_Hosting()
    {
        var discoveryDirectory = Directory.CreateTempSubdirectory("xamlmcp-winui-session-");
        try
        {
            var session = await Fixture.InvokeAsync(window => new WinUiXamlMcpSession(
                window.DispatcherQueue,
                new WinUiInspectorEndpoint(),
                new DesktopAgentServerOptions { DiscoveryDirectory = discoveryDirectory.FullName }));
            var registration = await Fixture.InvokeAsync(window => session.RegisterWindow(window));
            var discoveryPath = Path.Combine(discoveryDirectory.FullName, $"{Environment.ProcessId}.json");
            await WaitUntilAsync(() => File.Exists(discoveryPath));

            using (var document = JsonDocument.Parse(await File.ReadAllTextAsync(discoveryPath)))
            {
                Assert.Equal("winui", document.RootElement.GetProperty("frameworkId").GetString());
                Assert.Equal("XamlMcp.WinUI test host", document.RootElement.GetProperty("mainWindowTitle").GetString());
            }

            await Fixture.InvokeAsync(_ =>
            {
                registration.Dispose();
                return true;
            });
            await WaitUntilAsync(() => !File.Exists(discoveryPath));
            await session.DisposeAsync();
        }
        finally
        {
            discoveryDirectory.Delete(recursive: true);
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 200 && !condition(); attempt++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition(), "Timed out waiting for WinUI session lifecycle state.");
    }
}
