using Microsoft.UI.Xaml.Media;
using XamlMcp.Maui.Observation;
using XamlMcp.Protocol;
using XamlMcp.WinUI.Tests;
using Xunit;
using NativeBorder = Microsoft.UI.Xaml.Controls.Border;
using NativeCanvas = Microsoft.UI.Xaml.Controls.Canvas;
using NativeGrid = Microsoft.UI.Xaml.Controls.Grid;

namespace XamlMcp.Maui.Tests.Windows;

public sealed class WindowsMauiCoordinateBoundsProviderTests
{
    [Fact]
    public async Task Scaling_Should_Use_The_Root_XamlRoot_RasterizationScale()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var host = Assert.IsType<NativeGrid>(window.Content);
            var nativeRoot = new NativeBorder { Width = 100, Height = 80 };
            host.Children.Add(nativeRoot);
            var root = new TestLogicalElement();
            root.Handler = new TestElementHandler(root, nativeRoot);
            try
            {
                await Task.Yield();
                host.UpdateLayout();

                var found = new MauiCoordinateBoundsProvider()
                    .TryGetScaling(root, out var scaling);

                Assert.True(found);
                Assert.Equal(nativeRoot.XamlRoot.RasterizationScale, scaling, 6);
            }
            finally
            {
                root.Handler.DisconnectHandler();
                host.Children.Remove(nativeRoot);
            }
            return true;
        });
    }

    [Fact]
    public async Task Bounds_Should_Use_The_Platform_Transform()
    {
        await WinUiDispatcherFixture.Shared.InvokeAsync(async window =>
        {
            var host = Assert.IsType<NativeGrid>(window.Content);
            var nativeRoot = new NativeCanvas { Width = 100, Height = 80 };
            var nativeLeaf = new NativeBorder
            {
                Width = 10,
                Height = 10,
                RenderTransformOrigin = new global::Windows.Foundation.Point(0, 0),
                RenderTransform = new CompositeTransform
                {
                    ScaleX = 2,
                    ScaleY = 2,
                    TranslateX = 20,
                    TranslateY = 10,
                },
            };
            NativeCanvas.SetLeft(nativeLeaf, 5);
            NativeCanvas.SetTop(nativeLeaf, 5);
            nativeRoot.Children.Add(nativeLeaf);
            host.Children.Add(nativeRoot);
            var root = new TestLogicalElement();
            var leaf = new TestLogicalElement();
            root.Handler = new TestElementHandler(root, nativeRoot);
            leaf.Handler = new TestElementHandler(leaf, nativeLeaf);
            try
            {
                await Task.Yield();
                host.UpdateLayout();

                var found = new MauiCoordinateBoundsProvider()
                    .TryGetBounds(leaf, root, out var bounds);

                Assert.True(found);
                Assert.Equal(25, bounds.X, 6);
                Assert.Equal(15, bounds.Y, 6);
                Assert.Equal(nativeLeaf.ActualWidth * 2, bounds.Width, 6);
                Assert.Equal(nativeLeaf.ActualHeight * 2, bounds.Height, 6);
            }
            finally
            {
                root.Handler.DisconnectHandler();
                leaf.Handler.DisconnectHandler();
                host.Children.Remove(nativeRoot);
            }
            return true;
        });
    }
}
