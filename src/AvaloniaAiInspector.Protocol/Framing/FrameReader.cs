using System.Text;

namespace AvaloniaAiInspector.Protocol.Framing;

/// <summary>
/// Reads LSP-style frames: <c>Content-Length: N\r\n\r\n</c> followed by exactly N body bytes.
/// The frame-size limit is re-evaluated per frame so a host can widen it after authentication
/// (design §4). Not thread-safe: at most one <see cref="ReadFrameAsync"/> may be in flight per
/// instance — the scratch buffers are reused across calls.
/// </summary>
public sealed class FrameReader
{
    /// <summary>Hard cap on the header section, terminator included (design §4).</summary>
    public const int MaxHeaderBytes = 1024;

    private const string ContentLengthName = "content-length";

    private readonly Stream _stream;
    private readonly Func<int> _maxFrameBytes;
    private readonly byte[] _single = new byte[1];
    private readonly byte[] _headerBuffer = new byte[MaxHeaderBytes];

    /// <summary>Creates a reader over <paramref name="stream"/>; the stream is not owned.</summary>
    /// <param name="stream">Source stream.</param>
    /// <param name="maxFrameBytes">Evaluated once per frame, before the body is read.</param>
    public FrameReader(Stream stream, Func<int> maxFrameBytes)
    {
        _stream = stream ?? throw new ArgumentNullException(nameof(stream));
        _maxFrameBytes = maxFrameBytes ?? throw new ArgumentNullException(nameof(maxFrameBytes));
    }

    /// <summary>
    /// Reads the next frame's body, or null when the stream ends cleanly at a frame boundary.
    /// </summary>
    /// <exception cref="MalformedFrameException">Bad or missing header, or a truncated frame.</exception>
    /// <exception cref="FrameTooLargeException">Declared length exceeds the current limit.</exception>
    public async Task<byte[]?> ReadFrameAsync(CancellationToken cancellationToken = default)
    {
        var header = await ReadHeaderSectionAsync(cancellationToken).ConfigureAwait(false);
        if (header is null)
        {
            return null;
        }

        var declaredLength = ParseContentLength(header);
        var limit = _maxFrameBytes();
        if (declaredLength > limit)
        {
            throw new FrameTooLargeException(declaredLength, limit);
        }

        var body = new byte[declaredLength];
        var read = 0;
        while (read < declaredLength)
        {
            var n = await _stream.ReadAsync(body.AsMemory(read), cancellationToken).ConfigureAwait(false);
            if (n == 0)
            {
                throw new MalformedFrameException(
                    $"Stream ended {declaredLength - read} bytes short of the declared frame length.");
            }

            read += n;
        }

        return body;
    }

    private async Task<string?> ReadHeaderSectionAsync(CancellationToken cancellationToken)
    {
        var buffer = _headerBuffer;
        var length = 0;

        while (true)
        {
            var n = await _stream.ReadAsync(_single.AsMemory(0, 1), cancellationToken).ConfigureAwait(false);
            if (n == 0)
            {
                if (length == 0)
                {
                    return null;
                }

                throw new MalformedFrameException("Stream ended inside a frame header.");
            }

            if (_single[0] >= 0x80)
            {
                throw new MalformedFrameException(
                    $"Non-ASCII byte 0x{_single[0]:X2} in frame header.");
            }

            if (length == buffer.Length)
            {
                throw new MalformedFrameException(
                    $"Frame header exceeded {MaxHeaderBytes} bytes without a terminator.");
            }

            buffer[length++] = _single[0];

            if (length >= 4 &&
                buffer[length - 4] == (byte)'\r' && buffer[length - 3] == (byte)'\n' &&
                buffer[length - 2] == (byte)'\r' && buffer[length - 1] == (byte)'\n')
            {
                return Encoding.ASCII.GetString(buffer, 0, length - 4);
            }
        }
    }

    private static int ParseContentLength(string headerSection)
    {
        foreach (var line in headerSection.Split("\r\n"))
        {
            var separator = line.IndexOf(':');
            if (separator < 0)
            {
                continue;
            }

            if (!line.AsSpan(0, separator).Trim().Equals(ContentLengthName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = line.AsSpan(separator + 1).Trim();
            if (!int.TryParse(value, out var declared) || declared < 0)
            {
                throw new MalformedFrameException($"Invalid Content-Length value '{value}'.");
            }

            return declared;
        }

        throw new MalformedFrameException("Frame header has no Content-Length.");
    }
}
