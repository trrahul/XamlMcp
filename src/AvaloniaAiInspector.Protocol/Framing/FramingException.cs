namespace AvaloniaAiInspector.Protocol.Framing;

/// <summary>Base for frame-level transport failures; the connection is closed when one is thrown.</summary>
public abstract class FramingException : IOException
{
    private protected FramingException(string message)
        : base(message)
    {
    }
}

/// <summary>The incoming bytes do not form a valid frame (bad header, truncated body, ...).</summary>
public sealed class MalformedFrameException : FramingException
{
    /// <summary>Creates the exception with a description of what was malformed.</summary>
    public MalformedFrameException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// The frame's declared Content-Length exceeds the current limit. Thrown from the declared
/// length alone, before any body byte is read or allocated (design §4).
/// </summary>
public sealed class FrameTooLargeException : FramingException
{
    /// <summary>Creates the exception from the declared length and the limit it exceeded.</summary>
    public FrameTooLargeException(int declaredLength, int maxFrameBytes)
        : base($"Declared frame length {declaredLength} exceeds the limit of {maxFrameBytes} bytes.")
    {
        DeclaredLength = declaredLength;
        MaxFrameBytes = maxFrameBytes;
    }

    /// <summary>The Content-Length the peer declared.</summary>
    public int DeclaredLength { get; }

    /// <summary>The limit in force when the frame arrived.</summary>
    public int MaxFrameBytes { get; }
}
