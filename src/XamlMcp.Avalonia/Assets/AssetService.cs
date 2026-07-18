using System.Diagnostics;
using Avalonia.Platform;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Assets;

/// <summary>Implements the getAssets/openAsset RPCs over Avalonia.Platform.AssetLoader.</summary>
public sealed class AssetService
{
    /// <summary>Server-side ceiling on bytes read per call, regardless of the caller's requested MaxBytes.</summary>
    internal const int ServerMaxBytes = ResponseLimits.MaxBytes;

    /// <summary>Enumerates every <c>avares://</c> asset embedded across loaded assemblies.</summary>
    public AssetsResult GetAssets()
    {
        var uris = new List<string>();

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.IsDynamic)
            {
                continue;
            }

            var name = assembly.GetName().Name;
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            try
            {
                foreach (var uri in AssetLoader.GetAssets(new Uri($"avares://{name}/"), null))
                {
                    uris.Add(uri.ToString());
                }
            }
            catch (Exception ex)
            {
                // Assemblies without embedded Avalonia resources (no generated AvaloniaResources
                // manifest) throw from GetAssets - skip them, they simply contribute nothing.
                // Trace (not Debug - stripped in Release) so a corrupt manifest stays diagnosable.
                Trace.WriteLine($"getAssets: skipping '{name}': {ex.GetType().Name}");
            }
        }

        var sorted = uris.Distinct().Order(StringComparer.Ordinal).ToList();
        return new AssetsResult(sorted);
    }

    /// <summary>Reads one asset's bytes, capped at <c>Math.Min(request.MaxBytes, ServerMaxBytes)</c>.</summary>
    /// <exception cref="InspectorRpcException">Invalid/missing URI, non-avares scheme, or size over the cap.</exception>
    public OpenAssetResult OpenAsset(OpenAssetRequest request)
    {
        if (!Uri.TryCreate(request.Uri, UriKind.Absolute, out var uri))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, $"'{request.Uri}' is not a valid absolute URI.");
        }

        // The loader also serves legacy resm: manifest resources; the advertised surface is
        // avares-only - any other scheme would silently widen what a client can read.
        if (!string.Equals(uri.Scheme, "avares", StringComparison.OrdinalIgnoreCase))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"Only avares:// assets are served (got scheme '{uri.Scheme}').");
        }

        if (!AssetLoader.Exists(uri, null))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, $"Asset '{request.Uri}' does not exist.");
        }

        if (request.MaxBytes < 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                $"maxBytes must be non-negative (got {request.MaxBytes}).");
        }

        var cap = Math.Min(request.MaxBytes, ServerMaxBytes);

        using var stream = AssetLoader.Open(uri, null);
        // Read cap+1 bytes so an asset exactly at the cap does not falsely trip TooLarge, while
        // an asset one byte over it does - without buffering the whole (potentially huge) stream.
        var probe = new byte[cap + 1];
        var totalRead = 0;
        int read;
        while (totalRead < probe.Length
               && (read = stream.Read(probe, totalRead, probe.Length - totalRead)) > 0)
        {
            totalRead += read;
        }

        if (totalRead > cap)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"Asset '{request.Uri}' exceeds the {cap}-byte cap (at least {totalRead} bytes).");
        }

        var data = probe[..totalRead];
        return new OpenAssetResult(request.Uri, ContentTypeFor(uri), data.Length, data);
    }

    // Extension table, case-insensitive, else application/octet-stream.
    private static string ContentTypeFor(Uri uri)
        => Path.GetExtension(uri.AbsolutePath).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            ".ico" => "image/x-icon",
            ".svg" => "image/svg+xml",
            ".axaml" or ".xaml" => "application/xaml+xml",
            ".txt" => "text/plain",
            _ => "application/octet-stream",
        };
}
