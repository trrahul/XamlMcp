using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Windows;
using Xunit;

namespace XamlMcp.WinUI.Tests.Windows;

public sealed class WinUiWindowRegistryTests
{
    private static WinUiDispatcherFixture Fixture => WinUiDispatcherFixture.Shared;

    [Fact]
    public async Task Register_Should_Be_Idempotent_And_Reference_Count_Explicit_Tokens()
    {
        await Fixture.InvokeAsync(window =>
        {
            var registry = new WinUiWindowRegistry(window.DispatcherQueue);

            using var first = registry.Register(window);
            using var second = registry.Register(window);

            Assert.Equal(1, registry.Count);
            Assert.Single(registry.Roots);
            Assert.Same(window.Content, registry.Roots[0]);

            first.Dispose();
            Assert.Equal(1, registry.Count);
            second.Dispose();
            Assert.Equal(0, registry.Count);
            return true;
        });
    }

    [Fact]
    public async Task Closing_A_Registered_Secondary_Window_Should_Remove_It()
    {
        await Fixture.InvokeAsync(window =>
        {
            var registry = new WinUiWindowRegistry(window.DispatcherQueue);
            using var primary = registry.Register(window);
            var secondary = new Window
            {
                Title = "secondary",
                Content = new Grid { Width = 80, Height = 80 },
            };
            secondary.Activate();
            using var registration = registry.Register(secondary);
            Assert.Equal(2, registry.Count);

            secondary.Close();

            Assert.Equal(1, registry.Count);
            Assert.DoesNotContain(secondary, registry.Windows);
            return true;
        });
    }

    [Fact]
    public async Task Roots_Should_Reflect_A_Live_Window_Content_Replacement()
    {
        await Fixture.InvokeAsync(window =>
        {
            var original = window.Content;
            var replacement = new Grid { Width = 160, Height = 120 };
            var registry = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = registry.Register(window);
            try
            {
                window.Content = replacement;
                replacement.UpdateLayout();

                Assert.Same(replacement, Assert.Single(registry.Roots));
            }
            finally
            {
                window.Content = original;
            }
            return true;
        });
    }

    [Fact]
    public async Task Deactivated_Window_Should_Not_Become_Primary()
    {
        await Fixture.InvokeAsync(window =>
        {
            var registry = new WinUiWindowRegistry(window.DispatcherQueue);
            using var primaryRegistration = registry.Register(window);
            var secondary = new Window { Content = new Grid() };
            secondary.Activate();
            using var secondaryRegistration = registry.Register(secondary);
            try
            {
                registry.RecordActivation(window, WindowActivationState.CodeActivated);
                Assert.Same(window, registry.PrimaryWindow);

                registry.RecordActivation(secondary, WindowActivationState.Deactivated);

                Assert.Same(window, registry.PrimaryWindow);
            }
            finally
            {
                secondary.Close();
            }
            return true;
        });
    }

    [Fact]
    public async Task PointerActivated_Window_Should_Become_Primary()
    {
        await Fixture.InvokeAsync(window =>
        {
            var registry = new WinUiWindowRegistry(window.DispatcherQueue);
            using var primaryRegistration = registry.Register(window);
            var secondary = new Window { Content = new Grid() };
            secondary.Activate();
            using var secondaryRegistration = registry.Register(secondary);
            try
            {
                registry.RecordActivation(window, WindowActivationState.CodeActivated);
                Assert.Same(window, registry.PrimaryWindow);

                registry.RecordActivation(secondary, WindowActivationState.PointerActivated);

                Assert.Same(secondary, registry.PrimaryWindow);
            }
            finally
            {
                secondary.Close();
            }
            return true;
        });
    }

    [Fact]
    public async Task ResolveInputOwner_Should_Return_The_Window_Whose_XamlRoot_Owns_The_Target()
    {
        await Fixture.InvokeAsync(window =>
        {
            var registry = new WinUiWindowRegistry(window.DispatcherQueue);
            using var primary = registry.Register(window);
            var secondaryRoot = new Grid { Width = 80, Height = 80 };
            var secondary = new Window
            {
                Title = "input-owner-secondary",
                Content = secondaryRoot,
            };
            secondary.Activate();
            using var registration = registry.Register(secondary);
            try
            {
                secondaryRoot.UpdateLayout();

                var owner = registry.ResolveInputOwner(secondaryRoot);

                Assert.Same(secondary, owner.Window);
                Assert.Same(secondaryRoot, owner.Root);
                Assert.NotEqual(0, owner.Hwnd);
            }
            finally
            {
                secondary.Close();
            }
            return true;
        });
    }

    [Fact]
    public async Task IsRegisteredInputWindow_Should_Recognize_Each_Registered_Hwnd()
    {
        await Fixture.InvokeAsync(window =>
        {
            var registry = new WinUiWindowRegistry(window.DispatcherQueue);
            using var primary = registry.Register(window);
            var secondary = new Window
            {
                Title = "registered-input-secondary",
                Content = new Grid { Width = 80, Height = 80 },
            };
            secondary.Activate();
            using var registration = registry.Register(secondary);
            try
            {
                var primaryHwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
                var secondaryHwnd = WinRT.Interop.WindowNative.GetWindowHandle(secondary);

                Assert.True(registry.IsRegisteredInputWindow(primaryHwnd));
                Assert.True(registry.IsRegisteredInputWindow(secondaryHwnd));
                Assert.False(registry.IsRegisteredInputWindow((nint)(-1)));
            }
            finally
            {
                secondary.Close();
            }
            return true;
        });
    }

    [Fact]
    public async Task ResolveInputOwner_Should_Reject_A_Detached_Target()
    {
        await Fixture.InvokeAsync(window =>
        {
            var registry = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = registry.Register(window);

            var exception = Assert.Throws<InspectorRpcException>(
                () => registry.ResolveInputOwner(new Border()));

            Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
            return true;
        });
    }

    [Fact]
    public void Register_Should_Reject_Calls_Outside_The_Owning_Queue()
    {
        var registry = new WinUiWindowRegistry(Fixture.Window.DispatcherQueue);

        var exception = Assert.Throws<InvalidOperationException>(() => registry.Register(Fixture.Window));

        Assert.Contains("owning DispatcherQueue", exception.Message, StringComparison.Ordinal);
    }
}
