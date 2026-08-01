namespace XamlMcp.Protocol;

/// <summary>Finite bounds in root-logical coordinates.</summary>
public sealed record RectDto(double X, double Y, double Width, double Height);

/// <summary>One visual mapped to root-logical bounds.</summary>
public sealed record VisualMapEntryDto(
    NodeRef Reference,
    string Type,
    string? Name,
    RectDto Bounds);

/// <summary>Reason that a visual region could not be represented in a software capture.</summary>
public enum CaptureGapReason
{
    /// <summary>A native-host surface cannot be reproduced by software rendering.</summary>
    NativeSurface,
    /// <summary>The visual bounds cannot be transformed into root-logical coordinates.</summary>
    Untransformable,
    /// <summary>The visual could not be software-rendered.</summary>
    Unrenderable,
}

/// <summary>One partial-capture region omitted from a screenshot node map.</summary>
public sealed record CaptureGapDto(
    NodeRef? Reference,
    RectDto? Bounds,
    CaptureGapReason Reason);

/// <summary>Request for an ordered visual hit-test stack.</summary>
public sealed record HitTestRequest
{
    /// <summary>Logical x coordinate relative to the selected root.</summary>
    public double X { get; init; }

    /// <summary>Logical y coordinate relative to the selected root.</summary>
    public double Y { get; init; }

    /// <summary>Optional root target; omission requires exactly one app root.</summary>
    public TargetDto? Root { get; init; }
}

/// <summary>Ordered deepest-first visual stack at one logical coordinate.</summary>
public sealed record HitTestResult(
    long SnapshotId,
    double Scaling,
    IReadOnlyList<VisualMapEntryDto> Entries);
