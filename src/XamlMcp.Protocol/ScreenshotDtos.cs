namespace XamlMcp.Protocol;

/// <summary>Request for the screenshot RPC.</summary>
public sealed record ScreenshotRequest
{
    /// <summary>Node to capture; null captures the attached agent's first app root.</summary>
    public TargetDto? Target { get; init; }

    /// <summary>Resolved UI-thread-only reference; never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public NodeRef? Ref { get; init; }

    /// <summary>Framework color text for the background fill (e.g. "#FFFF0000"); null renders transparent.</summary>
    public string? Background { get; init; }

    /// <summary>Cap on the encoded PNG byte length; exceeding it reports too-large, not an oversized reply.</summary>
    public int MaxBytes { get; init; } = 2 * 1024 * 1024;

    /// <summary>Whether to include a same-capture visual node map and any capture gaps.</summary>
    public bool IncludeNodeMap { get; init; }
}

/// <summary>Result of the screenshot RPC: a PNG plus the pixel size and DPI scaling it was captured at.</summary>
public sealed record ScreenshotResult(
    string Format,
    int PixelWidth,
    int PixelHeight,
    double Scaling,
    byte[] Data,
    long? SnapshotId = null,
    IReadOnlyList<VisualMapEntryDto>? NodeMap = null,
    IReadOnlyList<CaptureGapDto>? Gaps = null);
