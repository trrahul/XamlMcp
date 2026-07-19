using System.Buffers.Binary;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Nodes;
using XamlMcp.WinUI.Rendering;
using XamlMcp.WinUI.Windows;
using Xunit;

namespace XamlMcp.WinUI.Tests.Rendering;

public sealed class WinUiScreenshotServiceTests
{
    [Fact]
    public async Task Capture_Should_Return_A_Scaled_Bounded_Png_For_Root_Element_And_Popup()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var element = new Border
            {
                Width = 20,
                Height = 10,
                Background = new SolidColorBrush(Colors.Red) { Opacity = 0.5 },
            };
            root.Children.Add(element);
            var popupChild = new Border { Width = 12, Height = 8, Background = new SolidColorBrush(Colors.Lime) };
            var popup = new Popup { XamlRoot = root.XamlRoot, Child = popupChild, IsOpen = true };
            var windows = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = windows.Register(window);
            try
            {
                await Task.Yield();
                root.UpdateLayout();
                var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
                var roots = new WinUiPopupRegistry(windows);
                var service = new WinUiScreenshotService(nodes, roots);
                var snapshot = nodes.BeginSnapshot();
                var elementRef = new NodeRef(snapshot, nodes.Record(element));
                var popupRef = new NodeRef(snapshot, nodes.Record(popupChild));

                var capture = await service.CaptureAsync(new ScreenshotRequest { Ref = elementRef });
                var rootCapture = await service.CaptureAsync(new ScreenshotRequest());
                var popupCapture = await service.CaptureAsync(new ScreenshotRequest { Ref = popupRef });

                Assert.Equal("png", capture.Format);
                Assert.Equal(element.XamlRoot.RasterizationScale, capture.Scaling, 6);
                Assert.InRange(capture.PixelWidth,
                    (int)Math.Floor(element.ActualWidth * capture.Scaling),
                    (int)Math.Ceiling(element.ActualWidth * capture.Scaling));
                Assert.Equal([137, 80, 78, 71, 13, 10, 26, 10], capture.Data[..8]);
                Assert.Equal(capture.PixelWidth,
                    BinaryPrimitives.ReadInt32BigEndian(capture.Data.AsSpan(16, 4)));
                Assert.True(rootCapture.PixelWidth > 0);
                Assert.True(popupCapture.PixelWidth > 0);

                var opaque = await service.CaptureAsync(new ScreenshotRequest
                {
                    Ref = elementRef,
                    Background = "#FF0000FF",
                });
                Assert.InRange(await FirstPixelAlphaAsync(capture.Data), (byte)1, (byte)254);
                Assert.Equal((byte)255, await FirstPixelAlphaAsync(opaque.Data));
                await AssertCodeAsync(InspectorErrorCode.TooLarge, () => service.CaptureAsync(
                    new ScreenshotRequest { Ref = elementRef, MaxBytes = 1 }));
            }
            finally
            {
                popup.IsOpen = false;
                root.Children.Remove(element);
            }
            return true;
        });
    }

    [Fact]
    public async Task Capture_Should_Reject_Invalid_Backgrounds_Caps_And_Collapsed_Content()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var root = Assert.IsType<Grid>(window.Content);
            var collapsed = new Border { Width = 10, Height = 10, Visibility = Visibility.Collapsed };
            root.Children.Add(collapsed);
            var windows = new WinUiWindowRegistry(window.DispatcherQueue);
            using var registration = windows.Register(window);
            try
            {
                var nodes = new WinUiNodeRegistry(window.DispatcherQueue);
                var service = new WinUiScreenshotService(nodes, new WinUiPopupRegistry(windows));
                var nodeRef = new NodeRef(nodes.BeginSnapshot(), nodes.Record(collapsed));
                await AssertCodeAsync(InspectorErrorCode.InvalidQuery,
                    () => service.CaptureAsync(new ScreenshotRequest { Ref = nodeRef }));
                await AssertCodeAsync(InspectorErrorCode.InvalidQuery,
                    () => service.CaptureAsync(new ScreenshotRequest { Background = "bad" }));
                await AssertCodeAsync(InspectorErrorCode.InvalidQuery,
                    () => service.CaptureAsync(new ScreenshotRequest { MaxBytes = 0 }));
            }
            finally { root.Children.Remove(collapsed); }
            return true;
        });
    }

    private static async Task AssertCodeAsync(InspectorErrorCode code, Func<Task> action)
        => Assert.Equal(code, (await Assert.ThrowsAsync<InspectorRpcException>(action)).Code);

    private static async Task<byte> FirstPixelAlphaAsync(byte[] png)
    {
        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream))
        {
            writer.WriteBytes(png);
            await writer.StoreAsync();
            writer.DetachStream();
        }
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var pixels = await decoder.GetPixelDataAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Straight,
            new BitmapTransform(),
            ExifOrientationMode.IgnoreExifOrientation,
            ColorManagementMode.DoNotColorManage);
        return pixels.DetachPixelData()[3];
    }
}
