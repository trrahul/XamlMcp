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

    /// <summary>Writes one frame and flushes.</summary>
    public async Task WriteFrameAsync(ReadOnlyMemory<byte> body, CancellationToken cancellationToken = default)
    {
        var header = Encoding.ASCII.GetBytes($"Content-Length: {body.Length}\r\n\r\n");
        await _stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await _stream.WriteAsync(body, cancellationToken).ConfigureAwait(false);
        await _stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
