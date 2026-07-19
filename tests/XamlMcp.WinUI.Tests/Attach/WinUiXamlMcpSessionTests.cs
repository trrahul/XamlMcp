using System.Text.Json;
using Microsoft.UI.Dispatching;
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
    public async Task Attach_Should_Install_The_DispatcherQueue_SynchronizationContext_When_Missing()
    {
        var attached = await Fixture.InvokeAsync(_ =>
        {
            SynchronizationContext.SetSynchronizationContext(null);

            var session = WinUiXamlMcp.Attach();

            return (session, SynchronizationContext.Current);
        });

        Assert.IsType<DispatcherQueueSynchronizationContext>(attached.Current);
        await attached.session.DisposeAsync();
    }

    [Fact]
    public async Task Attach_Should_Reject_And_Preserve_A_Custom_SynchronizationContext()
    {
        var outcome = await Fixture.InvokeAsync(_ =>
        {
            var original = SynchronizationContext.Current;
            var custom = new SynchronizationContext();
            WinUiXamlMcpSession? session = null;
            SynchronizationContext.SetSynchronizationContext(custom);
            try
            {
                var exception = Record.Exception(() => session = WinUiXamlMcp.Attach());
                return (session, exception, preserved: ReferenceEquals(custom, SynchronizationContext.Current));
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(original);
            }
        });

        if (outcome.session is not null) { await outcome.session.DisposeAsync(); }
        Assert.IsType<InvalidOperationException>(outcome.exception);
        Assert.True(outcome.preserved);
    }

    [Fact]
    public async Task Attach_Should_Reject_Replacement_While_The_Previous_Session_Is_Disposing()
    {
        var state = await Fixture.InvokeAsync(_ =>
        {
            var session = WinUiXamlMcp.Attach();
            var disposal = session.DisposeAsync().AsTask();
            WinUiXamlMcpSession? replacement = null;
            var exception = Record.Exception(() => replacement = WinUiXamlMcp.Attach());
            return (disposal, replacement, exception);
        });

        if (state.replacement is not null)
        {
            await state.replacement.DisposeAsync();
        }
        await state.disposal;

        var invalid = Assert.IsType<InvalidOperationException>(state.exception);
        Assert.Contains("disposal", invalid.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Session_Should_Keep_One_Server_And_Token_Across_Window_Churn()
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

            string? firstToken;
            using (var document = JsonDocument.Parse(await File.ReadAllTextAsync(discoveryPath)))
            {
                Assert.Equal("winui", document.RootElement.GetProperty("frameworkId").GetString());
                Assert.Equal("XamlMcp.WinUI test host", document.RootElement.GetProperty("mainWindowTitle").GetString());
                firstToken = document.RootElement.GetProperty("token").GetString();
            }

            await Fixture.InvokeAsync(_ =>
            {
                registration.Dispose();
                return true;
            });
            await Task.Delay(100);
            Assert.True(File.Exists(discoveryPath));

            var replacement = await Fixture.InvokeAsync(window => session.RegisterWindow(window));
            using (var document = JsonDocument.Parse(await File.ReadAllTextAsync(discoveryPath)))
            {
                Assert.Equal(firstToken, document.RootElement.GetProperty("token").GetString());
            }
            await Fixture.InvokeAsync(_ =>
            {
                replacement.Dispose();
                return true;
            });

            await session.DisposeAsync();
            await WaitUntilAsync(() => !File.Exists(discoveryPath));
        }
        finally
        {
            discoveryDirectory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task DisposeAsync_Should_Remove_Discovery_Before_Dispatcher_Cleanup_Completes()
    {
        var discoveryDirectory = Directory.CreateTempSubdirectory("xamlmcp-winui-dispose-");
        using var releaseQueue = new ManualResetEventSlim();
        try
        {
            var session = await Fixture.InvokeAsync(window => new WinUiXamlMcpSession(
                window.DispatcherQueue,
                new WinUiInspectorEndpoint(),
                new DesktopAgentServerOptions { DiscoveryDirectory = discoveryDirectory.FullName }));
            _ = await Fixture.InvokeAsync(window => session.RegisterWindow(window));
            var discoveryPath = Path.Combine(discoveryDirectory.FullName, $"{Environment.ProcessId}.json");
            await WaitUntilAsync(() => File.Exists(discoveryPath));

            var blockerStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Assert.True(Fixture.Window.DispatcherQueue.TryEnqueue(
                DispatcherQueuePriority.High,
                () =>
                {
                    blockerStarted.TrySetResult();
                    releaseQueue.Wait(TimeSpan.FromSeconds(2));
                }));
            await blockerStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

            var dispose = session.DisposeAsync().AsTask();
            try
            {
                for (var attempt = 0; attempt < 50 && File.Exists(discoveryPath); attempt++)
                {
                    await Task.Delay(10);
                }
                Assert.False(File.Exists(discoveryPath));
            }
            finally
            {
                releaseQueue.Set();
                await dispose;
            }
        }
        finally
        {
            releaseQueue.Set();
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
