using System.Buffers.Binary;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Nodes;
using XamlMcp.Wpf.Values;
using Xunit;

namespace XamlMcp.Wpf.Tests.Values;

public sealed class WpfScreenshotServiceTests
{
    [Fact]
    public async Task Capture_Should_Return_A_Dpi_Scaled_Png_For_A_Hosted_Visual()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            using var source = Host(new Border { Width = 20, Height = 10 }, 20, 10);
            var root = (Border)source.RootVisual;
            var (service, nodeRef) = CreateService(root, root);

            var result = service.Capture(new ScreenshotRequest { Ref = nodeRef });

            var scale = VisualTreeHelper.GetDpi(root).DpiScaleX;
            Assert.Equal("png", result.Format);
            Assert.Equal(scale, result.Scaling, 6);
            Assert.Equal((int)Math.Ceiling(root.RenderSize.Width * scale), result.PixelWidth);
            Assert.Equal((int)Math.Ceiling(root.RenderSize.Height * scale), result.PixelHeight);
            Assert.Equal([137, 80, 78, 71, 13, 10, 26, 10], result.Data[..8]);
            Assert.Equal(result.PixelWidth, BinaryPrimitives.ReadInt32BigEndian(result.Data.AsSpan(16, 4)));
            Assert.Equal(result.PixelHeight, BinaryPrimitives.ReadInt32BigEndian(result.Data.AsSpan(20, 4)));
            return 0;
        });
    }

    [Fact]
    public async Task Capture_Should_Composite_An_Optional_Background_And_Support_First_Root_Fallback()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            using var source = Host(new Border { Width = 4, Height = 4 }, 4, 4);
            var root = (Border)source.RootVisual;
            var service = new WpfScreenshotService(new WpfNodeRegistry(), new StaticRoots(root));

            var transparent = service.Capture(new ScreenshotRequest());
            var red = service.Capture(new ScreenshotRequest { Background = "#FFFF0000" });

            Assert.Equal(0, FirstPixelAlpha(transparent.Data));
            Assert.Equal((byte)255, FirstPixelAlpha(red.Data));
            Assert.Throws<InspectorRpcException>(() => service.Capture(
                new ScreenshotRequest { Background = "not-a-color" }));
            return 0;
        });
    }

    [Fact]
    public async Task Capture_Should_Reject_Stale_Unarranged_Oversized_And_Over_Cap_Requests()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var nodes = new WpfNodeRegistry();
            var snapshot = nodes.BeginSnapshot();
            var unarranged = new Border();
            var id = nodes.Record(unarranged);
            var service = new WpfScreenshotService(nodes, new StaticRoots(unarranged));

            AssertCode(InspectorErrorCode.InvalidQuery, () => service.Capture(
                new ScreenshotRequest { Ref = new NodeRef(snapshot, id) }));
            AssertCode(InspectorErrorCode.StaleSnapshot, () => service.Capture(
                new ScreenshotRequest { Ref = new NodeRef(snapshot - 1, id), MaxBytes = 0 }));

            var huge = new Border();
            huge.Measure(new Size(9000, 2));
            huge.Arrange(new Rect(0, 0, 9000, 2));
            var hugeRef = new NodeRef(nodes.BeginSnapshot(), nodes.Record(huge));
            AssertCode(InspectorErrorCode.TooLarge, () => service.Capture(
                new ScreenshotRequest { Ref = hugeRef }));

            using var source = Host(new Border { Width = 4, Height = 4 }, 4, 4);
            var root = (Border)source.RootVisual;
            var (bounded, rootRef) = CreateService(root, root);
            AssertCode(InspectorErrorCode.TooLarge, () => bounded.Capture(
                new ScreenshotRequest { Ref = rootRef, MaxBytes = 1 }));
            AssertCode(InspectorErrorCode.InvalidQuery, () => bounded.Capture(
                new ScreenshotRequest { Ref = rootRef, MaxBytes = 0 }));
            return 0;
        });
    }

    private static byte FirstPixelAlpha(byte[] png)
    {
        using var stream = new MemoryStream(png);
        var frame = BitmapDecoder.Create(
            stream,
            BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad).Frames[0];
        var pixel = new byte[4];
        frame.CopyPixels(new Int32Rect(0, 0, 1, 1), pixel, 4, 0);
        return pixel[3];
    }

    private static HwndSource Host(Visual visual, int width, int height)
        => new(new HwndSourceParameters("screenshot-host")
        {
            Width = width,
            Height = height,
            WindowStyle = 0,
        })
        {
            RootVisual = visual,
        };

    private static (WpfScreenshotService Service, NodeRef Ref) CreateService(
        DependencyObject node,
        DependencyObject root)
    {
        var nodes = new WpfNodeRegistry();
        var snapshot = nodes.BeginSnapshot();
        var id = nodes.Record(node);
        return (new WpfScreenshotService(nodes, new StaticRoots(root)), new NodeRef(snapshot, id));
    }

    private static void AssertCode(InspectorErrorCode code, Action action)
        => Assert.Equal(code, Assert.Throws<InspectorRpcException>(action).Code);

    private sealed class StaticRoots(params DependencyObject[] roots) : IWpfRootsProvider
    {
        public IReadOnlyList<DependencyObject> GetRoots() => roots;
    }
}
