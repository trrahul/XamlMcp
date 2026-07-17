namespace AvaloniaAiInspector.Protocol;

/// <summary>Request for the screenshot RPC (design §8.4). Property-style with init defaults so
/// wire params can omit everything.</summary>
public sealed record ScreenshotRequest
{
    /// <summary>Node to capture; null captures the first app root from <c>IRootsProvider</c>.</summary>
    public NodeRef? Ref { get; init; }

    /// <summary>Background fill, <c>Color.Parse</c>'able (e.g. "#FFFF0000"); null renders with a
    /// transparent background.</summary>
    public string? Background { get; init; }

    /// <summary>Cap on the encoded PNG byte length; exceeding it reports <c>too-large</c> instead
    /// of an oversized response (design §4 bounded responses).</summary>
    public int MaxBytes { get; init; } = 2 * 1024 * 1024;
}

/// <summary>Result of the screenshot RPC: a PNG plus the pixel size and DPI scaling it was
/// captured at (design §8.4).</summary>
public sealed record ScreenshotResult(
    string Format,
    int PixelWidth,
    int PixelHeight,
    double Scaling,
    byte[] Data);
