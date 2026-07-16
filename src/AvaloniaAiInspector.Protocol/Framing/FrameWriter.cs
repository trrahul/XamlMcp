using System.Buffers;
using System.Text;

namespace AvaloniaAiInspector.Protocol.Framing;

/// <summary>Writes LSP-style frames: <c>Content-Length: N\r\n\r\n</c> followed by the body (design §4).</summary>
public sealed class FrameWriter
{
    private readonly Stream _stream;

    /// <summary>Creates a writer over <paramref name="stream"/>; the stream is not owned.</summary>
    public FrameWriter(Stream stream)
    {
        _stream = stream ?? throw new ArgumentNullException(nameof(stream));
    }

    /// <summary>Writes one frame as a single stream write, then flushes.</summary>
    public async Task WriteFrameAsync(ReadOnlyMemory<byte> body, CancellationToken cancellationToken = default)
    {
        var headerText = $"Content-Length: {body.Length}\r\n\r\n";
        var total = headerText.Length + body.Length;
        var rented = ArrayPool<byte>.Shared.Rent(total);
        try
        {
            var headerLength = Encoding.ASCII.GetBytes(headerText, rented);
            body.Span.CopyTo(rented.AsSpan(headerLength));
            await _stream.WriteAsync(rented.AsMemory(0, total), cancellationToken).ConfigureAwait(false);
            await _stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }
}
