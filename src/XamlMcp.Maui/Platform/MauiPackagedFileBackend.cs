using Microsoft.Maui.Storage;

namespace XamlMcp.Maui.Platform;

/// <summary>Opens manifest-approved files through MAUI's cross-platform packaged-file abstraction.</summary>
internal sealed class MauiPackagedFileBackend : IMauiPackagedFileBackend
{
    public async ValueTask<Stream> OpenAsync(
        string logicalName,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logicalName);
        cancellationToken.ThrowIfCancellationRequested();
        var stream = await FileSystem.Current.OpenAppPackageFileAsync(logicalName);
        if (cancellationToken.IsCancellationRequested)
        {
            await stream.DisposeAsync();
            cancellationToken.ThrowIfCancellationRequested();
        }
        return stream;
    }
}
