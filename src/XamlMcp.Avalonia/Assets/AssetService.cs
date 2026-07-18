using Avalonia.Platform;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Assets;

/// <summary>
/// Implements the getAssets/openAsset RPCs (design §7): embedded-resource enumeration and
/// capped reads over <c>Avalonia.Platform.AssetLoader</c>. Although no Avalonia *objects* are
/// touched, the loader's assembly-name cache (<c>AssemblyDescriptorResolver._assemblyNameCache</c>,
/// identical on 11.3.18 and master) is a plain unsynchronized Dictionary shared with the
/// inspected app's own UI-thread asset loads - so the dispatch cases MUST run through the
/// serialized UI dispatcher like every other tool (M6 review finding).
/// </summary>
public sealed class AssetService
{
    /// <summary>Server-side ceiling on bytes read per <see cref="OpenAsset"/> call, regardless of
    /// what the caller requests via <see cref="OpenAssetRequest.MaxBytes"/> (design §7).</summary>
    internal const int ServerMaxBytes = 8 * 1024 * 1024;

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
            catch (Exception)
            {
                // Assemblies without embedded Avalonia resources (no generated AvaloniaResources
                // manifest) throw from GetAssets - skip them, they simply contribute nothing.
            }
        }

        var sorted = uris.Distinct().Order(StringComparer.Ordinal).ToList();
        return new AssetsResult(sorted);
    }

    /// <summary>Reads one asset's bytes, capped at <c>Math.Min(request.MaxBytes, ServerMaxBytes)</c>.</summary>
    /// <exception cref="InspectorRpcException">
    /// <see cref="InspectorErrorCode.InvalidQuery"/> if <c>request.Uri</c> does not parse as a URI
    /// or the asset does not exist; <see cref="InspectorErrorCode.TooLarge"/> if the asset exceeds
    /// the effective cap.
    /// </exception>
    public OpenAssetResult OpenAsset(OpenAssetRequest request)
    {
        if (!Uri.TryCreate(request.Uri, UriKind.Absolute, out var uri))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, $"'{request.Uri}' is not a valid absolute URI.");
        }

        // The loader also serves legacy resm: manifest resources; the advertised surface is
        // avares-only (design §7) - any other scheme would silently widen what a client can read.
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

    // Extension table per design §7 - case-insensitive, else application/octet-stream.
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
