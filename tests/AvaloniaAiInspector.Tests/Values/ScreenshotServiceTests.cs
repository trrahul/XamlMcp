using Avalonia.Controls;
using Avalonia.Media.Imaging;
using AvaloniaAiInspector.Agent.Nodes;
using AvaloniaAiInspector.Agent.Values;
using AvaloniaAiInspector.Protocol;
using AvaloniaAiInspector.Protocol.JsonRpc;
using AvaloniaAiInspector.Tests.Compat;
using AvaloniaAiInspector.Tests.Nodes;
using Xunit;

namespace AvaloniaAiInspector.Tests.Values;

public class ScreenshotServiceTests
{
    private static void AssertPngSignature(byte[] bytes)
    {
        Assert.True(bytes.Length > 8, "expected non-empty PNG bytes");
        Assert.Equal(0x89, bytes[0]);
        Assert.Equal((byte)'P', bytes[1]);
        Assert.Equal((byte)'N', bytes[2]);
        Assert.Equal((byte)'G', bytes[3]);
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

        // A second BeginSnapshot (as a fresh getTree call would trigger) invalidates staleRef.
        await HeadlessFixture.Dispatch(() => registry.BeginSnapshot());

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

        // A second BeginSnapshot (as a fresh getTree call would trigger) invalidates staleRef.
        await HeadlessFixture.Dispatch(() => registry.BeginSnapshot());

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
}
