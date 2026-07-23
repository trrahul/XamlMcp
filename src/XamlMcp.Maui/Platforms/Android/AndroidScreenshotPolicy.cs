namespace XamlMcp.Maui.Platforms.Android;

internal readonly record struct AndroidPixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

internal enum AndroidPixelCopyOutcome
{
    Success,
    UnknownFailure,
    Timeout,
    SourceUnavailable,
    SourceInvalid,
    DestinationInvalid,
}

internal enum AndroidScreenshotSizeOutcome
{
    Valid,
    Empty,
    SideTooLarge,
    TotalTooLarge,
}

/// <summary>Pure geometry, status, and resource limits used by Android screenshot capture.</summary>
internal static class AndroidScreenshotPolicy
{
    public static bool IsPixelCopyAvailable(int apiLevel) => apiLevel >= 26;

    public static AndroidPixelRect ToWindowRect(
        AndroidPixelRect screenRect,
        int windowScreenX,
        int windowScreenY,
        int windowWidth,
        int windowHeight)
        => new(
            Math.Clamp(screenRect.Left - windowScreenX, 0, windowWidth),
            Math.Clamp(screenRect.Top - windowScreenY, 0, windowHeight),
            Math.Clamp(screenRect.Right - windowScreenX, 0, windowWidth),
            Math.Clamp(screenRect.Bottom - windowScreenY, 0, windowHeight));

    public static AndroidPixelCopyOutcome MapStatus(int status)
        => status switch
        {
            0 => AndroidPixelCopyOutcome.Success,
            2 => AndroidPixelCopyOutcome.Timeout,
            3 => AndroidPixelCopyOutcome.SourceUnavailable,
            4 => AndroidPixelCopyOutcome.SourceInvalid,
            5 => AndroidPixelCopyOutcome.DestinationInvalid,
            _ => AndroidPixelCopyOutcome.UnknownFailure,
        };

    public static AndroidScreenshotSizeOutcome ValidateSize(
        int width,
        int height,
        int maxSide,
        long maxPixels)
    {
        if (width <= 0 || height <= 0) { return AndroidScreenshotSizeOutcome.Empty; }
        if (width > maxSide || height > maxSide) { return AndroidScreenshotSizeOutcome.SideTooLarge; }
        return (long)width * height > maxPixels
            ? AndroidScreenshotSizeOutcome.TotalTooLarge
            : AndroidScreenshotSizeOutcome.Valid;
    }

    public static bool CanUseCanvasFallback(bool isSurfaceBacked) => !isSurfaceBacked;
}
