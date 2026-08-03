using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using XamlMcp.Avalonia.Interaction;
using XamlMcp.Avalonia.Nodes;
using XamlMcp.Avalonia.Values;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Tests.Compat;
using XamlMcp.Tests.Nodes;
using Xunit;

namespace XamlMcp.Tests.Values;

public class ScreenshotServiceTests
{
    [Fact]
    public async Task Capture_NodeMap_Should_Return_A_Valid_Fallback_And_Unrenderable_Gap_When_Render_Is_Atomic()
    {
        var result = await HeadlessFixture.Dispatch(() =>
        {
            var bad = new ThrowingRenderControl { Name = "Bad", Width = 20, Height = 20 };
            var root = new Canvas
            {
                Name = "Root",
                Width = 40,
                Height = 30,
                Children = { bad },
            };
            root.Measure(new global::Avalonia.Size(40, 30));
            root.Arrange(new global::Avalonia.Rect(0, 0, 40, 30));
            var nodes = new NodeRegistry();
            var snapshot = nodes.BeginSnapshot();
            var rootRef = new NodeRef(snapshot, nodes.Record(root));

            return new ScreenshotService(nodes, new ListRootsProvider()).Capture(
                new ScreenshotRequest { Ref = rootRef, IncludeNodeMap = true });
        });

        AssertPngSignature(result.Data);
        var rootEntry = Assert.Single(result.NodeMap!, entry => entry.Name == "Root");
        var gap = Assert.Single(result.Gaps!, item => item.Reason == CaptureGapReason.Unrenderable);
        Assert.Equal(rootEntry.Reference, gap.Reference);
        Assert.Equal(rootEntry.Bounds, gap.Bounds);
    }

    [Fact]
    public async Task Capture_NodeMap_Should_Intersect_All_Ancestor_Bounds_And_Explicit_Clips()
    {
        var result = await HeadlessFixture.Dispatch(() =>
        {
            var child = new Border { Name = "Clipped", Width = 30, Height = 20 };
            Canvas.SetLeft(child, 10);
            var inner = new Canvas
            {
                Width = 30,
                Height = 30,
                Clip = new global::Avalonia.Media.RectangleGeometry(
                    new global::Avalonia.Rect(0, 0, 15, 30)),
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
            var window = new Window { Width = 100, Height = 60, Content = root };
            window.Show();
            try
            {
                return new ScreenshotService(new NodeRegistry(), new ListRootsProvider(window))
                    .Capture(new ScreenshotRequest { IncludeNodeMap = true });
            }
            finally
            {
                window.Close();
            }
        });

        var entry = Assert.Single(result.NodeMap!, item => item.Name == "Clipped");
        Assert.Equal(new RectDto(25, 0, 5, 20), entry.Bounds);
    }

    [Fact]
    public async Task Capture_With_NodeMap_Should_Return_Clipped_FrontToBack_RoundTrippable_Entries_And_Native_Gaps()
    {
        var registry = new NodeRegistry();

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var back = new Border { Name = "Back", Width = 70, Height = 50 };
            var button = new CheckBox { Name = "Target", Width = 40, Height = 30 };
            var native = new NativeControlHost { Name = "Native", Width = 12, Height = 10 };
            Canvas.SetLeft(back, 5);
            Canvas.SetTop(back, 5);
            Canvas.SetLeft(button, 80);
            Canvas.SetTop(button, 60);
            Canvas.SetLeft(native, 20);
            Canvas.SetTop(native, 20);
            back.ZIndex = 0;
            button.ZIndex = 10;
            native.ZIndex = 20;
            var canvas = new Canvas
            {
                Name = "Root",
                Width = 100,
                Height = 80,
                Children = { native, button, back },
            };
            var window = new Window { Width = 100, Height = 80, Content = canvas };
            window.Show();

            var oldSnapshot = registry.BeginSnapshot();
            var rootRef = new NodeRef(oldSnapshot, registry.Record(canvas));
            var service = new ScreenshotService(registry, new ListRootsProvider(window));
            var captured = service.Capture(new ScreenshotRequest
            {
                Ref = rootRef,
                IncludeNodeMap = true,
            });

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

            var props = new PropertyService(registry).GetProps(new PropsRequest { Ref = mappedButton.Reference });
            Assert.Contains(props.Properties, property => property.Name == "Name");
            new ActionService(registry).InvokeAction(new ActionRequest
            {
                Ref = mappedButton.Reference,
                Pattern = "toggle",
            });
            Assert.True(button.IsChecked);

            window.Close();
            return captured;
        });

        AssertPngSignature(result.Data);
    }

    [Fact]
    public async Task Capture_Without_NodeMap_Should_Not_Create_A_Snapshot_Or_Map_Metadata()
    {
        var registry = new NodeRegistry();
        var initialSnapshotId = registry.CurrentSnapshotId;
        var result = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Width = 20, Height = 10 };
            window.Show();
            var captured = new ScreenshotService(registry, new ListRootsProvider(window))
                .Capture(new ScreenshotRequest());
            window.Close();
            return captured;
        });

        Assert.Equal(initialSnapshotId, registry.CurrentSnapshotId);
        Assert.Null(result.SnapshotId);
        Assert.Null(result.NodeMap);
        Assert.Null(result.Gaps);
    }

    private static void AssertPngSignature(byte[] bytes)
    {
        Assert.True(bytes.Length > 8, "expected non-empty PNG bytes");
        Assert.Equal(0x89, bytes[0]);
        Assert.Equal((byte)'P', bytes[1]);
        Assert.Equal((byte)'N', bytes[2]);
        Assert.Equal((byte)'G', bytes[3]);
    }

    private sealed class ThrowingRenderControl : Control
    {
        public override void Render(DrawingContext context)
            => throw new InvalidOperationException("deliberate render failure");
    }

    [Fact]
    public async Task Capture_Of_A_Shown_Window_Should_Report_Window_Pixel_Size_And_Decode()
    {
        var registry = new NodeRegistry();

        var (result, decodedSize) = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Width = 120, Height = 80 };
            window.Show();

            var service = new ScreenshotService(registry, new ListRootsProvider(window));
            var captured = service.Capture(new ScreenshotRequest());

            window.Close();

            // Decode inside the dispatch: Bitmap's ctor needs the Avalonia platform render
            // interface resolved via the ambient locator, which only exists on the UI thread.
            using var decoded = new Bitmap(new MemoryStream(captured.Data));
            return (captured, decoded.PixelSize);
        });

        AssertPngSignature(result.Data);
        Assert.Equal("png", result.Format);
        Assert.Equal(120, result.PixelWidth);
        Assert.Equal(80, result.PixelHeight);
        Assert.Equal(1.0, result.Scaling);

        Assert.True(decodedSize.Width > 0 && decodedSize.Height > 0);
    }

    [Fact]
    public async Task Capture_Of_A_Child_Control_Should_Use_The_Childs_Bounds_Not_The_Windows()
    {
        var registry = new NodeRegistry();

        var result = await HeadlessFixture.Dispatch(() =>
        {
            var border = new Border { Width = 40, Height = 30 };
            var window = new Window { Width = 120, Height = 80, Content = border };
            window.Show();

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(border);

            var service = new ScreenshotService(registry, new ListRootsProvider(window));
            var captured = service.Capture(
                new ScreenshotRequest { Ref = new NodeRef(snapshotId, nodeId) });

            window.Close();
            return captured;
        });

        Assert.Equal(40, result.PixelWidth);
        Assert.Equal(30, result.PixelHeight);
    }

    [Fact]
    public async Task Capture_With_A_Background_Should_Produce_Different_Bytes_Than_Transparent()
    {
        var registry = new NodeRegistry();

        var (transparent, withBackground) = await HeadlessFixture.Dispatch(() =>
        {
            var border = new Border { Width = 40, Height = 40 };
            var window = new Window { Width = 100, Height = 100, Content = border };
            window.Show();

            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(border);
            var reference = new NodeRef(snapshotId, nodeId);

            var service = new ScreenshotService(registry, new ListRootsProvider(window));
            var transparentResult = service.Capture(new ScreenshotRequest { Ref = reference });
            var backgroundResult = service.Capture(
                new ScreenshotRequest { Ref = reference, Background = "#FFFF0000" });

            window.Close();
            return (transparentResult.Data, backgroundResult.Data);
        });

        Assert.NotEqual(transparent, withBackground);
    }

    [Fact]
    public async Task Capture_With_A_Tiny_MaxBytes_Should_Throw_TooLarge()
    {
        var registry = new NodeRegistry();

        var ex = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Width = 120, Height = 80 };
            window.Show();

            var service = new ScreenshotService(registry, new ListRootsProvider(window));
            var caught = Assert.Throws<InspectorRpcException>(
                () => service.Capture(new ScreenshotRequest { MaxBytes = 10 }));

            window.Close();
            return caught;
        });

        Assert.Equal(InspectorErrorCode.TooLarge, ex.Code);
    }

    [Fact]
    public async Task Capture_With_A_Nonpositive_MaxBytes_Should_Throw_InvalidQuery()
    {
        var registry = new NodeRegistry();

        var ex = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Width = 120, Height = 80 };
            window.Show();

            var service = new ScreenshotService(registry, new ListRootsProvider(window));
            var caught = Assert.Throws<InspectorRpcException>(
                () => service.Capture(new ScreenshotRequest { MaxBytes = 0 }));

            window.Close();
            return caught;
        });

        Assert.Equal(InspectorErrorCode.InvalidQuery, ex.Code);
    }

    [Fact]
    public async Task Capture_With_A_Stale_Ref_Should_Throw_StaleSnapshot()
    {
        var registry = new NodeRegistry();

        var staleRef = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);
            return new NodeRef(snapshotId, nodeId);
        });

        // The current plus previous three snapshots are retained; four fresh snapshots evict staleRef.
        await HeadlessFixture.Dispatch(() =>
        {
            for (var index = 0; index < 4; index++) registry.BeginSnapshot();
            return 0;
        });

        var service = new ScreenshotService(registry, new ListRootsProvider());
        var ex = await HeadlessFixture.Dispatch(() => Assert.Throws<InspectorRpcException>(
            () => service.Capture(new ScreenshotRequest { Ref = staleRef })));

        Assert.Equal(InspectorErrorCode.StaleSnapshot, ex.Code);
    }

    [Fact]
    public async Task Capture_With_A_Stale_Ref_And_Nonpositive_MaxBytes_Should_Throw_StaleSnapshot()
    {
        var registry = new NodeRegistry();

        var staleRef = await HeadlessFixture.Dispatch(() =>
        {
            var button = new Button();
            var snapshotId = registry.BeginSnapshot();
            var nodeId = registry.Record(button);
            return new NodeRef(snapshotId, nodeId);
        });

        // The current plus previous three snapshots are retained; four fresh snapshots evict staleRef.
        await HeadlessFixture.Dispatch(() =>
        {
            for (var index = 0; index < 4; index++) registry.BeginSnapshot();
            return 0;
        });

        var service = new ScreenshotService(registry, new ListRootsProvider());

        // Order proof: staleness (Ref present) must be checked before MaxBytes, so a request that
        // is invalid on both counts still reports StaleSnapshot, not InvalidQuery.
        var ex = await HeadlessFixture.Dispatch(() => Assert.Throws<InspectorRpcException>(
            () => service.Capture(new ScreenshotRequest { Ref = staleRef, MaxBytes = 0 })));

        Assert.Equal(InspectorErrorCode.StaleSnapshot, ex.Code);
    }

    [Fact]
    public async Task Capture_With_An_Unparseable_Background_Should_Throw_InvalidQuery()
    {
        var registry = new NodeRegistry();

        var ex = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Width = 120, Height = 80 };
            window.Show();

            var service = new ScreenshotService(registry, new ListRootsProvider(window));
            var caught = Assert.Throws<InspectorRpcException>(
                () => service.Capture(new ScreenshotRequest { Background = "not-a-color" }));

            window.Close();
            return caught;
        });

        Assert.Equal(InspectorErrorCode.InvalidQuery, ex.Code);
    }

    [Fact]
    public async Task Capture_With_No_Ref_And_No_Roots_Should_Throw_InvalidQuery()
    {
        var registry = new NodeRegistry();
        await HeadlessFixture.Dispatch(() => registry.BeginSnapshot());

        var service = new ScreenshotService(registry, new ListRootsProvider());
        var ex = await HeadlessFixture.Dispatch(() => Assert.Throws<InspectorRpcException>(
            () => service.Capture(new ScreenshotRequest())));

        Assert.Equal(InspectorErrorCode.InvalidQuery, ex.Code);
    }

    // Server-side resource ceilings apply before any bitmap allocation, so a client-supplied
    // MaxBytes cannot be used to smuggle an oversized allocation past the server. A 9000px-wide
    // window exceeds the MaxSidePixels cap even though MaxBytes is set as high as possible.
    [Fact]
    public async Task Capture_Of_An_Oversized_Window_Should_Throw_TooLarge_Regardless_Of_MaxBytes()
    {
        var registry = new NodeRegistry();

        var ex = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Width = 9000, Height = 100 };
            window.Show();

            var service = new ScreenshotService(registry, new ListRootsProvider(window));
            var caught = Assert.Throws<InspectorRpcException>(
                () => service.Capture(new ScreenshotRequest { MaxBytes = int.MaxValue }));

            window.Close();
            return caught;
        });

        Assert.Equal(InspectorErrorCode.TooLarge, ex.Code);
    }

    // The background composite's fill/dest rects must use the final bitmap's
    // own logical size, not the source DIP bounds - PixelSize.FromSize rounds up (Math.Ceiling),
    // so a fractional-size visual otherwise leaves the rounded-up edge row/column uncomposited
    // (transparent) even when a background was requested. Both captures below render nothing
    // visible (no Background on the Border itself), isolating the composite fill from any
    // content/scaling interaction: the only source of a byte difference is whether the fill/dest
    // rect reaches the true edge of the final bitmap.
    [Fact]
    public async Task Capture_With_Background_Of_A_Fractional_Size_Visual_Should_Fill_To_The_Rounded_Edge()
    {
        var registry = new NodeRegistry();

        var (reference, fractional) = await HeadlessFixture.Dispatch(() =>
        {
            // PixelSize.FromSize(100.5, 1.0) ceils to 101 (and 50.5 -> 51) - an integer-sized
            // control of that exact rounded size is byte-for-byte what a correctly-filled
            // fractional capture should produce.
            var referenceBorder = new Border { Width = 101, Height = 51 };
            var referenceWindow = new Window { Width = 200, Height = 200, Content = referenceBorder };
            referenceWindow.Show();
            var referenceSnapshot = registry.BeginSnapshot();
            var referenceRef = new NodeRef(referenceSnapshot, registry.Record(referenceBorder));
            var referenceService =
                new ScreenshotService(registry, new ListRootsProvider(referenceWindow));
            var referenceResult = referenceService.Capture(
                new ScreenshotRequest { Ref = referenceRef, Background = "#FFFF0000" });
            referenceWindow.Close();

            var fractionalBorder = new Border { Width = 100.5, Height = 50.5, UseLayoutRounding = false };
            var fractionalWindow = new Window { Width = 200, Height = 200, Content = fractionalBorder };
            fractionalWindow.Show();
            var fractionalSnapshot = registry.BeginSnapshot();
            var fractionalRef = new NodeRef(fractionalSnapshot, registry.Record(fractionalBorder));
            var fractionalService =
                new ScreenshotService(registry, new ListRootsProvider(fractionalWindow));
            var fractionalResult = fractionalService.Capture(
                new ScreenshotRequest { Ref = fractionalRef, Background = "#FFFF0000" });
            fractionalWindow.Close();

            return (referenceResult, fractionalResult);
        });

        Assert.Equal(101, fractional.PixelWidth);
        Assert.Equal(51, fractional.PixelHeight);
        Assert.Equal(reference.Data, fractional.Data);
    }
}
