namespace XamlMcp.Maui.Platform;

/// <summary>Opens a build-manifest-approved packaged file by logical name.</summary>
internal interface IMauiPackagedFileBackend
{
    ValueTask<Stream> OpenAsync(string logicalName, CancellationToken cancellationToken);
}
