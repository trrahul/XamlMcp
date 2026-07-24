using System.Buffers.Binary;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using XamlMcp.Maui.Platform;
using XamlMcp.Maui.Platforms.Windows;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Tests;
using Xunit;

namespace XamlMcp.Maui.Tests.Windows;

public sealed class WindowsMauiScreenshotBackendTests
{
    [Fact]
    public async Task Capture_Should_Render_Root_And_Node_With_Scale_Background_And_Caps()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var platform = new Border
            {
                Width = 24,
                Height = 12,
                Background = new SolidColorBrush(Colors.Red) { Opacity = 0.5 },
            };
            root.Children.Add(platform);
            var journal = new MauiPlatformJournal();
            var windows = new WindowsMauiWindowRegistry(journal);
            windows.Register(window);
            var (_, _, lease) = WindowsMauiTestObjects.Lease(platform, window);
            using (lease)
            {
                try
                {
                    await Task.Yield();
                    root.UpdateLayout();
                    var backend = new WindowsMauiScreenshotBackend(windows);
                    var node = await backend.CaptureAsync(lease, new ScreenshotRequest(), default);
                    var rootImage = await backend.CaptureAsync(null, new ScreenshotRequest(), default);
                    var opaque = await backend.CaptureAsync(lease,
                        new ScreenshotRequest { Background = "#FF0000FF" }, default);

                    Assert.Equal("png", node.Format);
                    Assert.Equal(platform.XamlRoot.RasterizationScale, node.Scaling, 6);
                    Assert.Equal([137, 80, 78, 71, 13, 10, 26, 10], node.Data[..8]);
                    Assert.Equal(node.PixelWidth,
                        BinaryPrimitives.ReadInt32BigEndian(node.Data.AsSpan(16, 4)));
                    Assert.True(rootImage.PixelWidth > 0);
                    Assert.True(rootImage.PixelHeight > 0);
                    Assert.True(opaque.Data.Length > 0);
                    await AssertCode(InspectorErrorCode.TooLarge, () => backend.CaptureAsync(
                        lease, new ScreenshotRequest { MaxBytes = 1 }, default));
                    await AssertCode(InspectorErrorCode.InvalidQuery, () => backend.CaptureAsync(
                        lease, new ScreenshotRequest { Background = "bad" }, default));
                }
                finally
                {
                    windows.Unregister(window);
                    root.Children.Remove(platform);
                }
            }
            return true;
        });
    }

    [Fact]
    public async Task Capture_Should_Reject_Collapsed_Detached_And_Cancelled_Targets()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var platform = new Border { Width = 10, Height = 10, Visibility = Visibility.Collapsed };
            root.Children.Add(platform);
            var windows = new WindowsMauiWindowRegistry(new MauiPlatformJournal());
            windows.Register(window);
            var (_, handler, lease) = WindowsMauiTestObjects.Lease(platform, window);
            using (lease)
            {
                var backend = new WindowsMauiScreenshotBackend(windows);
                await AssertCode(InspectorErrorCode.InvalidQuery,
                    () => backend.CaptureAsync(lease, new ScreenshotRequest(), default));
                handler.DisconnectHandler();
                await AssertCode(InspectorErrorCode.UnsupportedCapability,
                    () => backend.CaptureAsync(lease, new ScreenshotRequest(), default));
                using var cancelled = new CancellationTokenSource();
                cancelled.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => backend.CaptureAsync(
                    null, new ScreenshotRequest(), cancelled.Token));
            }
            windows.Unregister(window);
            root.Children.Remove(platform);
            return true;
        });
    }

    private static async Task AssertCode(InspectorErrorCode code, Func<Task> action)
        => Assert.Equal(code, (await Assert.ThrowsAsync<InspectorRpcException>(action)).Code);
}
