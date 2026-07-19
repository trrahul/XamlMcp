namespace XamlMcp.Maui;

/// <summary>Shared response-allocation ceilings for MAUI screenshots, hashes, and assets.</summary>
internal static class MauiResponseLimits
{
    public const int MaxBytes = 8 * 1024 * 1024;
    public const int MaxSidePixels = 8192;
    public const int MaxTotalPixels = 16_777_216;
}
