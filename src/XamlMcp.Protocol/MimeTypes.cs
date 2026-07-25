namespace XamlMcp.Protocol;

/// <summary>The single content-type table shared by every agent's asset-serving RPC (finding 50);
/// the union of what Avalonia/WPF/WinUI/MAUI each independently maintained.</summary>
public static class MimeTypes
{
    /// <summary>Returns the content type for <paramref name="pathOrName"/>'s extension
    /// (case-insensitive), or <c>application/octet-stream</c> when the extension is unknown.</summary>
    public static string ForExtension(string pathOrName)
        => Path.GetExtension(pathOrName).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            ".ico" => "image/x-icon",
            ".webp" => "image/webp",
            ".svg" => "image/svg+xml",
            ".xaml" or ".axaml" => "application/xaml+xml",
            ".json" => "application/json",
            ".xml" => "application/xml",
            ".txt" => "text/plain",
            ".html" or ".htm" => "text/html",
            ".css" => "text/css",
            ".js" => "text/javascript",
            ".pdf" => "application/pdf",
            _ => "application/octet-stream",
        };
}
