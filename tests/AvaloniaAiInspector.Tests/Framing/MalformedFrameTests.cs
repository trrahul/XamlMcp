using System.Text;
using AvaloniaAiInspector.Protocol.Framing;
using Xunit;

namespace AvaloniaAiInspector.Tests.Framing;

public class MalformedFrameTests
{
    private const int DefaultMax = 1024 * 1024;

    private static FrameReader ReaderOver(string raw, int max = DefaultMax)
        => new(new MemoryStream(Encoding.ASCII.GetBytes(raw)), () => max);

    [Fact]
    public async Task Declared_Length_Above_Limit_Should_Throw_Before_Reading_Body()
    {
        var header = Encoding.ASCII.GetBytes("Content-Length: 999999\r\n\r\n");
        var stream = new BodyReadTrapStream(header);
        var reader = new FrameReader(stream, () => 8192);

        var ex = await Assert.ThrowsAsync<FrameTooLargeException>(() => reader.ReadFrameAsync());
        Assert.Equal(999999, ex.DeclaredLength);
        Assert.Equal(8192, ex.MaxFrameBytes);
        Assert.False(stream.BodyReadAttempted, "reader must reject from the declared length alone");
    }

    [Fact]
    public async Task Non_Numeric_Content_Length_Should_Throw_Malformed()
    {
        var reader = ReaderOver("Content-Length: banana\r\n\r\n");
        await Assert.ThrowsAsync<MalformedFrameException>(() => reader.ReadFrameAsync());
    }

    [Fact]
    public async Task Negative_Content_Length_Should_Throw_Malformed()
    {
        var reader = ReaderOver("Content-Length: -5\r\n\r\n");
        await Assert.ThrowsAsync<MalformedFrameException>(() => reader.ReadFrameAsync());
    }

    [Fact]
    public async Task Missing_Content_Length_Header_Should_Throw_Malformed()
    {
        var reader = ReaderOver("Content-Type: application/json\r\n\r\n");
        await Assert.ThrowsAsync<MalformedFrameException>(() => reader.ReadFrameAsync());
    }

    [Fact]
    public async Task Header_Section_Exceeding_Cap_Should_Throw_Malformed()
    {
        var reader = ReaderOver("X-Filler: " + new string('a', 2000) + "\r\n\r\nContent-Length: 2\r\n\r\n{}");
        await Assert.ThrowsAsync<MalformedFrameException>(() => reader.ReadFrameAsync());
    }

    [Fact]
    public async Task Eof_Inside_Header_Should_Throw_Malformed()
    {
        var reader = ReaderOver("Content-Len");
        await Assert.ThrowsAsync<MalformedFrameException>(() => reader.ReadFrameAsync());
    }

    [Fact]
    public async Task Eof_Inside_Body_Should_Throw_Malformed()
    {
        var reader = ReaderOver("Content-Length: 10\r\n\r\n{}");
        await Assert.ThrowsAsync<MalformedFrameException>(() => reader.ReadFrameAsync());
    }

    [Fact]
    public async Task Non_Ascii_Byte_In_Header_Should_Throw_Malformed()
    {
        var bytes = Encoding.ASCII.GetBytes("Content-Length: 2\r\nX-Bad: ?\r\n\r\n{}");
        bytes[Array.IndexOf(bytes, (byte)'?')] = 0xC3;
        var reader = new FrameReader(new MemoryStream(bytes), () => DefaultMax);

        await Assert.ThrowsAsync<MalformedFrameException>(() => reader.ReadFrameAsync());
    }

    [Fact]
    public async Task Pending_Read_Should_Honor_Cancellation()
    {
        var stream = new NeverCompletingStream();
        var reader = new FrameReader(stream, () => DefaultMax);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.ReadFrameAsync(cts.Token));
    }

    /// <summary>Serves the given header bytes, then flags and faults any further read.</summary>
    private sealed class BodyReadTrapStream(byte[] header) : Stream
    {
        private int _position;

        public bool BodyReadAttempted { get; private set; }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(Span<byte> buffer)
        {
            if (_position >= header.Length)
            {
                BodyReadAttempted = true;
                throw new InvalidOperationException("Body byte was read.");
            }

            buffer[0] = header[_position++];
            return 1;
        }

        public override int Read(byte[] buffer, int offset, int count)
            => Read(buffer.AsSpan(offset, count));

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => new(Read(buffer.Span));

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>A read blocks until the token cancels; models a peer that sends nothing.</summary>
    private sealed class NeverCompletingStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
