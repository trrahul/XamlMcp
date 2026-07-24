using Microsoft.Maui;
using Microsoft.UI.Xaml.Controls;
using XamlMcp.Maui.Platform;
using XamlMcp.Maui.Platforms.Windows;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Tests;
using Xunit;

namespace XamlMcp.Maui.Tests.Windows;

public sealed class WindowsMauiViewResolverTests
{
    [Fact]
    public async Task Resolve_Should_Bind_The_Current_Handler_View_Window_Hwnd_And_Dispatcher()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var platform = new Border { Width = 20, Height = 10 };
            root.Children.Add(platform);
            var journal = new MauiPlatformJournal();
            var windows = new WindowsMauiWindowRegistry(journal);
            windows.Register(window);
            var logical = new TestLogicalElement();
            var handler = new TestElementHandler(logical, platform);
            logical.Handler = handler;
            try
            {
                root.UpdateLayout();
                using var lease = await new WindowsMauiViewResolver(windows)
                    .ResolveAsync(logical, CancellationToken.None);

                Assert.Same(platform, lease.PlatformView);
                var owner = Assert.IsType<WindowsMauiViewOwner>(lease.Owner);
                Assert.Same(window, owner.Window);
                Assert.NotEqual(0, owner.Hwnd);
                Assert.Same(window.DispatcherQueue, owner.DispatcherQueue);
                lease.EnsureCurrent();

                logical.Handler = new TestElementHandler(logical, platform);
                Assert.Equal(InspectorErrorCode.UnsupportedCapability,
                    Assert.Throws<InspectorRpcException>(lease.EnsureCurrent).Code);
            }
            finally
            {
                windows.Unregister(window);
                root.Children.Remove(platform);
            }
            return true;
        });
    }

    [Fact]
    public async Task Resolve_Should_Reject_Wrong_Virtual_View_Platform_Type_And_Detached_View()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var journal = new MauiPlatformJournal();
            var windows = new WindowsMauiWindowRegistry(journal);
            windows.Register(window);
            var resolver = new WindowsMauiViewResolver(windows);
            var logical = new TestLogicalElement();
            try
            {
                logical.Handler = new TestElementHandler(new TestLogicalElement(), new Border());
                await AssertUnsupported(() => resolver.ResolveAsync(logical, CancellationToken.None).AsTask());
                logical.Handler = new TestElementHandler(logical, new object());
                await AssertUnsupported(() => resolver.ResolveAsync(logical, CancellationToken.None).AsTask());
                logical.Handler = new TestElementHandler(logical, new Border());
                await AssertUnsupported(() => resolver.ResolveAsync(logical, CancellationToken.None).AsTask());
            }
            finally { windows.Unregister(window); }
            return true;
        });
    }

    [Fact]
    public async Task Window_Registry_Should_Be_Idempotent_And_Record_Lifecycle_Transitions()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var journal = new MauiPlatformJournal();
            var windows = new WindowsMauiWindowRegistry(journal);
            windows.Register(window);
            windows.Register(window);
            windows.Activated(window);
            windows.VisibilityChanged(window, false);
            windows.Unregister(window);
            windows.Unregister(window);

            Assert.Equal(["window-created", "window-activated", "window-hidden", "window-closed"],
                journal.Since(0, 10).Entries.Select(entry => entry.Kind));
            return true;
        });
    }

    [Fact]
    public async Task Window_Registry_Should_Recognize_Each_Registered_Input_Hwnd()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(window =>
        {
            var secondary = new Microsoft.UI.Xaml.Window
            {
                Content = new Grid { Width = 80, Height = 80 },
            };
            secondary.Activate();
            var registry = new WindowsMauiWindowRegistry(new MauiPlatformJournal());
            registry.Register(window);
            registry.Register(secondary);
            try
            {
                var primaryHwnd = Microsoft.Maui.Platform.WindowExtensions.GetWindowHandle(window);
                var secondaryHwnd = Microsoft.Maui.Platform.WindowExtensions.GetWindowHandle(secondary);

                Assert.True(registry.IsRegisteredInputWindow(primaryHwnd));
                Assert.True(registry.IsRegisteredInputWindow(secondaryHwnd));
                Assert.False(registry.IsRegisteredInputWindow((nint)(-1)));
            }
            finally
            {
                registry.Unregister(secondary);
                registry.Unregister(window);
                secondary.Close();
            }
            return true;
        });
    }

    private static async Task AssertUnsupported(Func<Task> action)
        => Assert.Equal(InspectorErrorCode.UnsupportedCapability,
            (await Assert.ThrowsAsync<InspectorRpcException>(action)).Code);
}
