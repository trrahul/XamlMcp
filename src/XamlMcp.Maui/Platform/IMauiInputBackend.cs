using XamlMcp.Protocol;

namespace XamlMcp.Maui.Platform;

/// <summary>Executes the honest input mechanism supported by one platform.</summary>
internal interface IMauiInputBackend
{
    bool SupportsRaw { get; }
    string Mechanism { get; }

    Task<InputResult> SendAsync(
        MauiPlatformViewLease? target,
        InputRequest request,
        CancellationToken cancellationToken);
}
