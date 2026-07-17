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
            bitmap.Save(stream);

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
