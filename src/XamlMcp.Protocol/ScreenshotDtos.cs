namespace XamlMcp.Protocol;

/// <summary>Request for the screenshot RPC.</summary>
public sealed record ScreenshotRequest
{
    /// <summary>Node to capture; null captures the first app root from <c>IRootsProvider</c>.</summary>
    public NodeRef? Ref { get; init; }

    /// <summary>Background fill, Color.Parse'able (e.g. "#FFFF0000"); null renders transparent.</summary>
    public string? Background { get; init; }

    /// <summary>Cap on the encoded PNG byte length; exceeding it reports too-large, not an oversized reply.</summary>
    public int MaxBytes { get; init; } = 2 * 1024 * 1024;
}

/// <summary>Result of the screenshot RPC: a PNG plus the pixel size and DPI scaling it was captured at.</summary>
public sealed record ScreenshotResult(
    string Format,
    int PixelWidth,
    int PixelHeight,
    double Scaling,
    byte[] Data);
