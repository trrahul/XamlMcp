using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Interaction;
using XamlMcp.Wpf.Nodes;
using XamlMcp.Wpf.Values;
using Xunit;

namespace XamlMcp.Wpf.Tests.Values;

public sealed class WpfScreenshotServiceTests
{
    [Fact]
    public async Task Capture_NodeMap_Should_Return_A_Valid_Fallback_And_Unrenderable_Gap_When_Render_Is_Atomic()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var bad = new Border { Name = "Bad", Width = 20, Height = 20 };
            var root = new Canvas
            {
                Name = "Root",
                Width = 40,
                Height = 30,
                Children = { bad },
            };
            using var source = Host(root, 40, 30);
            root.UpdateLayout();
            var nodes = new WpfNodeRegistry();
            var snapshot = nodes.BeginSnapshot();
            var rootRef = new NodeRef(snapshot, nodes.Record(root));

            var result = new WpfScreenshotService(
                nodes,
                new StaticRoots(),
                static (_, _) => throw new InvalidOperationException("deliberate render failure")).Capture(
                new ScreenshotRequest { Ref = rootRef, IncludeNodeMap = true });

            Assert.Equal([137, 80, 78, 71, 13, 10, 26, 10], result.Data[..8]);
            var rootEntry = Assert.Single(result.NodeMap!, entry => entry.Name == "Root");
            var gap = Assert.Single(result.Gaps!, item => item.Reason == CaptureGapReason.Unrenderable);
            Assert.Equal(rootEntry.Reference, gap.Reference);
            Assert.Equal(rootEntry.Bounds, gap.Bounds);
            return 0;
        });
    }

    [Fact]
    public async Task Capture_NodeMap_Should_Intersect_All_Ancestor_Bounds_And_Explicit_Clips()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var child = new Border { Name = "Clipped", Width = 30, Height = 20 };
            Canvas.SetLeft(child, 10);
            var inner = new Canvas
            {
                Width = 30,
                Height = 30,
                Clip = new RectangleGeometry(new Rect(0, 0, 15, 30)),
                Children = { child },
            };
            Canvas.SetLeft(inner, 5);
            var outer = new Canvas
            {
                Width = 50,
                Height = 40,
                ClipToBounds = true,
                Children = { inner },
            };
            Canvas.SetLeft(outer, 10);
            var root = new Canvas { Width = 100, Height = 60, Children = { outer } };
            using var source = Host(root, 100, 60);
            root.UpdateLayout();

            var result = new WpfScreenshotService(new WpfNodeRegistry(), new StaticRoots(root))
                .Capture(new ScreenshotRequest { IncludeNodeMap = true });

            var entry = Assert.Single(result.NodeMap!, item => item.Name == "Clipped");
            Assert.Equal(new RectDto(25, 0, 5, 20), entry.Bounds);
            return 0;
        });
    }

    [Fact]
    public async Task Capture_With_NodeMap_Should_Return_Clipped_FrontToBack_RoundTrippable_Entries_And_Native_Gaps()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            var back = new Border { Name = "Back", Width = 70, Height = 50 };
            var button = new CheckBox { Name = "Target", Width = 40, Height = 30 };
            var native = new TestHwndHost { Name = "Native", Width = 12, Height = 10 };
            Canvas.SetLeft(back, 5);
            Canvas.SetTop(back, 5);
            Canvas.SetLeft(button, 80);
            Canvas.SetTop(button, 60);
            Canvas.SetLeft(native, 20);
            Canvas.SetTop(native, 20);
            Panel.SetZIndex(back, 0);
            Panel.SetZIndex(button, 10);
            Panel.SetZIndex(native, 20);
            var canvas = new Canvas
            {
                Name = "Root",
                Width = 100,
                Height = 80,
                Children = { native, button, back },
            };
            using var source = Host(canvas, 100, 80);
            canvas.UpdateLayout();

            var nodes = new WpfNodeRegistry();
            var oldSnapshot = nodes.BeginSnapshot();
            var rootRef = new NodeRef(oldSnapshot, nodes.Record(canvas));
            var captured = new WpfScreenshotService(nodes, new StaticRoots(canvas)).Capture(
                new ScreenshotRequest { Ref = rootRef, IncludeNodeMap = true });

            var map = Assert.IsAssignableFrom<IReadOnlyList<VisualMapEntryDto>>(captured.NodeMap);
            var mappedButton = Assert.Single(map, entry => entry.Name == "Target");
            var mappedBack = Assert.Single(map, entry => entry.Name == "Back");
            var mappedNative = Assert.Single(map, entry => entry.Name == "Native");
            var mappedRoot = Assert.Single(map, entry => entry.Name == "Root");
            var orderedMap = map.ToList();
            Assert.Equal(new RectDto(80, 60, 20, 20), mappedButton.Bounds);
            Assert.True(orderedMap.IndexOf(mappedNative) < orderedMap.IndexOf(mappedButton));
            Assert.True(orderedMap.IndexOf(mappedButton) < orderedMap.IndexOf(mappedBack));
            Assert.True(orderedMap.IndexOf(mappedBack) < orderedMap.IndexOf(mappedRoot));
            Assert.All(map, entry => Assert.Equal(captured.SnapshotId, entry.Reference.SnapshotId));
            Assert.Equal(oldSnapshot + 1, captured.SnapshotId);

            var gap = Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<CaptureGapDto>>(captured.Gaps));
            Assert.Equal(CaptureGapReason.NativeSurface, gap.Reason);
            Assert.Equal(mappedNative.Reference, gap.Reference);
            Assert.Equal(mappedNative.Bounds, gap.Bounds);

            var props = new WpfPropertyService(nodes).GetProps(new PropsRequest { Ref = mappedButton.Reference });
            Assert.Contains(props.Properties, property => property.Name == "Name");
            new WpfActionService(nodes).InvokeAction(new ActionRequest
            {
                Ref = mappedButton.Reference,
                Pattern = "toggle",
            });
            Assert.True(button.IsChecked);
            Assert.Equal([137, 80, 78, 71, 13, 10, 26, 10], captured.Data[..8]);
            return 0;
        });
    }

    [Fact]
    public async Task Capture_Without_NodeMap_Should_Not_Create_A_Snapshot_Or_Map_Metadata()
    {
        await using var fixture = new WpfStaFixture();
        await fixture.InvokeAsync(() =>
        {
            using var source = Host(new Border { Width = 20, Height = 10 }, 20, 10);
            var root = (Border)source.RootVisual;
            var nodes = new WpfNodeRegistry();
            var initialSnapshotId = nodes.CurrentSnapshotId;
            var result = new WpfScreenshotService(nodes, new StaticRoots(root)).Capture(new ScreenshotRequest());

            Assert.Equal(initialSnapshotId, nodes.CurrentSnapshotId);
            Assert.Null(result.SnapshotId);
            Assert.Null(result.NodeMap);
            Assert.Null(result.Gaps);
            return 0;
        });
    }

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

    private sealed class TestHwndHost : HwndHost
    {
        protected override HandleRef BuildWindowCore(HandleRef hwndParent)
            => new(this, CreateWindowEx(0, "static", "", 0x40000000,
                0, 0, 1, 1, hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero));

        protected override void DestroyWindowCore(HandleRef hwnd)
        {
            if (hwnd.Handle != IntPtr.Zero) DestroyWindow(hwnd.Handle);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWindowEx(
            int exStyle, string className, string windowName, int style,
            int x, int y, int width, int height, IntPtr parent, IntPtr menu,
            IntPtr instance, IntPtr parameter);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyWindow(IntPtr hwnd);
    }

}
