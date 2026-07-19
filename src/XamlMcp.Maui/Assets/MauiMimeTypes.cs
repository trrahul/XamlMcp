namespace XamlMcp.Maui.Assets;

internal static class MauiMimeTypes
{
    public static string ForLogicalName(string logicalName)
        => Path.GetExtension(logicalName).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".svg" => "image/svg+xml",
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
