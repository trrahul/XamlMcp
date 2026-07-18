namespace XamlMcp.Avalonia;

/// <summary>Server-side bounded-response ceilings shared by screenshot, asset, and pixel-hash paths.</summary>
internal static class ResponseLimits
{
    // A client's MaxBytes can only lower this cap, never raise it.
    public const int MaxBytes = 8 * 1024 * 1024;
    public const int MaxSidePixels = 8192;
    public const int MaxTotalPixels = 16_777_216;
}
