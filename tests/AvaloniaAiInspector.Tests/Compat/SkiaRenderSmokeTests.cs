using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Xunit;

namespace AvaloniaAiInspector.Tests.Compat;

public class SkiaRenderSmokeTests
{
    [Fact]
    public async Task Rendering_A_Shown_Window_To_A_Bitmap_Should_Produce_Png_Bytes()
    {
        var bytes = await HeadlessFixture.Dispatch(() =>
        {
            var window = new Window { Width = 100, Height = 50 };
            window.Show();

            using var bitmap = new RenderTargetBitmap(new PixelSize(100, 50));
            bitmap.Render(window);

            using var stream = new MemoryStream();
            // Save(Stream, int?) is the only Save(Stream) overload on 11.x; on 12.x it still
            // exists but is [Obsolete] in favor of Save(Stream, BitmapEncoderOptions) - suppressed
            // so the same call compiles warning-free across the matrix.
#pragma warning disable CS0618
            bitmap.Save(stream);
#pragma warning restore CS0618

            window.Close();
            return stream.ToArray();
        });

        Assert.True(bytes.Length > 8, "expected non-empty PNG bytes; the headless drawing stub writes nothing");
        Assert.Equal(0x89, bytes[0]);
        Assert.Equal((byte)'P', bytes[1]);
        Assert.Equal((byte)'N', bytes[2]);
        Assert.Equal((byte)'G', bytes[3]);
    }
}
