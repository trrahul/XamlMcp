using System.Text.Json;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Maui.Assets;

/// <summary>Validated deterministic inventory of application-owned MAUI raw assets.</summary>
internal sealed record MauiAssetManifest(int Version, IReadOnlyList<string> Assets)
{
    public const string ReservedLogicalName = "xamlmcp/maui-assets.json";
    public const int CurrentVersion = 1;
    public const int MaximumAssets = 10_000;

    public static MauiAssetManifest Create(IEnumerable<string> logicalNames)
    {
        ArgumentNullException.ThrowIfNull(logicalNames);
        var normalized = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var candidate in logicalNames)
        {
            var name = Normalize(candidate);
            if (string.Equals(name, ReservedLogicalName, StringComparison.Ordinal))
            {
                continue;
            }
            if (!normalized.Add(name))
            {
                throw Invalid($"duplicate MAUI asset logical name '{name}'");
            }
            if (normalized.Count > MaximumAssets)
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.TooLarge,
                    $"MAUI asset manifest exceeds {MaximumAssets} entries");
            }
        }
        return new MauiAssetManifest(CurrentVersion, normalized.ToArray());
    }

    public byte[] ToJsonBytes()
        => JsonSerializer.SerializeToUtf8Bytes(
            new ManifestDto(Version, Assets),
            InspectorJson.Options);

    public static async Task<MauiAssetManifest> ReadAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        try
        {
            var dto = await JsonSerializer.DeserializeAsync<ManifestDto>(
                stream,
                InspectorJson.Options,
                cancellationToken).ConfigureAwait(false);
            if (dto is null || dto.Version != CurrentVersion || dto.Assets is null)
            {
                throw Invalid("MAUI asset manifest has an unsupported schema");
            }
            var manifest = Create(dto.Assets);
            if (manifest.Assets.Count != dto.Assets.Count)
            {
                throw Invalid("MAUI asset manifest contains its reserved logical name");
            }
            return manifest;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (InspectorRpcException)
        {
            throw;
        }
        catch (JsonException)
        {
            throw Invalid("MAUI asset manifest is malformed");
        }
    }

    internal static string Normalize(string? candidate)
    {
        if (string.IsNullOrEmpty(candidate))
        {
            throw Invalid("MAUI asset logical names must not be empty");
        }
        var name = candidate.Replace('\\', '/');
        if (name[0] == '/'
            || name[^1] == '/'
            || name.Contains("//", StringComparison.Ordinal)
            || name.IndexOfAny(['\0', ':', '?', '#']) >= 0
            || name.Any(character => character < ' ')
            || name.Split('/').Any(segment => segment is "." or ".." or ""))
        {
            throw Invalid($"invalid MAUI asset logical name '{candidate}'");
        }
        return name;
    }

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);

    private sealed record ManifestDto(int Version, IReadOnlyList<string> Assets);
}
