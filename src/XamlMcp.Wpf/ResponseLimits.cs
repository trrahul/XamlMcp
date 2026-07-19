namespace XamlMcp.Wpf;

/// <summary>Shared response-allocation ceilings for WPF screenshots, render hashes, and assets.</summary>
internal static class ResponseLimits
{
    public const int MaxSidePixels = 8192;
    public const int MaxTotalPixels = 16_777_216;
    public const int MaxBytes = 8 * 1024 * 1024;
}
