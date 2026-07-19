using Microsoft.Maui.Storage;
using XamlMcp.Maui.Platform;

namespace XamlMcp.Maui.Platforms.Android;

/// <summary>Opens manifest-approved files through MAUI's Android packaged-file abstraction.</summary>
internal sealed class AndroidMauiPackagedFileBackend : IMauiPackagedFileBackend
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
