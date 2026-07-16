using System.Text;
using AvaloniaAiInspector.Protocol.Framing;
using Xunit;

namespace AvaloniaAiInspector.Tests.Framing;

public class FrameRoundTripTests
{
    private const int DefaultMax = 1024 * 1024;

    [Fact]
    public async Task Writing_Then_Reading_A_Frame_Should_Return_The_Same_Bytes()
    {
        using var stream = new MemoryStream();
        var body = Encoding.UTF8.GetBytes("""{"jsonrpc":"2.0","id":1,"method":"tree"}""");

        await new FrameWriter(stream).WriteFrameAsync(body);
        stream.Position = 0;

        var read = await new FrameReader(stream, () => DefaultMax).ReadFrameAsync();
        Assert.Equal(body, read);
    }

    [Fact]
    public async Task Two_Frames_Written_Back_To_Back_Should_Read_In_Order()
    {
        using var stream = new MemoryStream();
        var writer = new FrameWriter(stream);
        var first = Encoding.UTF8.GetBytes("""{"id":1}""");
        var second = Encoding.UTF8.GetBytes("""{"id":2,"padding":"x"}""");

        await writer.WriteFrameAsync(first);
        await writer.WriteFrameAsync(second);
        stream.Position = 0;

        var reader = new FrameReader(stream, () => DefaultMax);
        Assert.Equal(first, await reader.ReadFrameAsync());
        Assert.Equal(second, await reader.ReadFrameAsync());
    }

    [Fact]
    public async Task Reading_An_Empty_Stream_Should_Return_Null()
    {
        using var stream = new MemoryStream();
        var reader = new FrameReader(stream, () => DefaultMax);

        Assert.Null(await reader.ReadFrameAsync());
    }

    [Fact]
    public async Task Reading_After_The_Last_Frame_Should_Return_Null()
    {
        using var stream = new MemoryStream();
        var body = Encoding.UTF8.GetBytes("""{"id":1}""");
        await new FrameWriter(stream).WriteFrameAsync(body);
        stream.Position = 0;

        var reader = new FrameReader(stream, () => DefaultMax);
        Assert.NotNull(await reader.ReadFrameAsync());
        Assert.Null(await reader.ReadFrameAsync());
    }

    [Fact]
    public async Task Multibyte_Utf8_Body_Should_Survive_Round_Trip()
    {
        using var stream = new MemoryStream();
        var body = Encoding.UTF8.GetBytes("""{"text":"héllo — ✓ 日本語"}""");

        await new FrameWriter(stream).WriteFrameAsync(body);
        stream.Position = 0;

        var read = await new FrameReader(stream, () => DefaultMax).ReadFrameAsync();
        Assert.Equal(body, read);
    }
}
