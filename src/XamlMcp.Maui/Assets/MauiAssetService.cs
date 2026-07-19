using XamlMcp.Maui.Platform;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Maui.Assets;

/// <summary>Enumerates manifest-approved MAUI assets and opens only currently issued identifiers.</summary>
internal sealed class MauiAssetService(IMauiPackagedFileBackend backend)
{
    private const string IdentifierPrefix = "maui-asset:///";
    private readonly object _gate = new();
    private IReadOnlyDictionary<string, string> _issued =
        new Dictionary<string, string>(StringComparer.Ordinal);

    public async Task<AssetsResult> GetAssetsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var stream = await OpenBackendAsync(
            MauiAssetManifest.ReservedLogicalName,
            cancellationToken).ConfigureAwait(false);
        var manifest = await MauiAssetManifest.ReadAsync(stream, cancellationToken).ConfigureAwait(false);
        var issued = manifest.Assets.ToDictionary(Identifier, name => name, StringComparer.Ordinal);
        lock (_gate)
        {
            _issued = issued;
        }
        return new AssetsResult(issued.Keys.Order(StringComparer.Ordinal).ToArray());
    }

    public async Task<OpenAssetResult> OpenAssetAsync(
        OpenAssetRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (request.MaxBytes <= 0)
        {
            throw Invalid("maxBytes must be positive");
        }

        string logicalName;
        lock (_gate)
        {
            if (!_issued.TryGetValue(request.Uri, out logicalName!))
            {
                throw Invalid("asset id was not issued by the latest MAUI enumeration");
            }
        }

        await using var stream = await OpenBackendAsync(logicalName, cancellationToken)
            .ConfigureAwait(false);
        var cap = Math.Min(request.MaxBytes, MauiResponseLimits.MaxBytes);
        long? expectedLength = null;
        if (stream.CanSeek)
        {
            try
            {
                expectedLength = stream.Length;
            }
            catch (NotSupportedException)
            {
            }
        }
        if (expectedLength > cap)
        {
            throw TooLarge(cap);
        }

        using var output = expectedLength is >= 0 and <= int.MaxValue
            ? new MemoryStream((int)expectedLength.Value)
            : new MemoryStream();
        var buffer = new byte[Math.Min(81920, cap + 1)];
        while (true)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }
            if (output.Length + read > cap)
            {
                throw TooLarge(cap);
            }
            output.Write(buffer, 0, read);
        }
        if (expectedLength is not null && output.Length != expectedLength.Value)
        {
            throw Invalid("the enumerated MAUI asset changed or ended while reading");
        }
        var data = output.ToArray();
        return new OpenAssetResult(
            request.Uri,
            MauiMimeTypes.ForLogicalName(logicalName),
            data.LongLength,
            data);
    }

    private async ValueTask<Stream> OpenBackendAsync(
        string logicalName,
        CancellationToken cancellationToken)
    {
        try
        {
            return await backend.OpenAsync(logicalName, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (InspectorRpcException)
        {
            throw;
        }
        catch (Exception)
        {
            throw Invalid("the enumerated MAUI asset is unavailable");
        }
    }

    private static string Identifier(string logicalName)
        => IdentifierPrefix + string.Join('/', logicalName.Split('/').Select(Uri.EscapeDataString));

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);

    private static InspectorRpcException TooLarge(int cap)
        => new(InspectorErrorCode.TooLarge, $"MAUI asset exceeds the {cap}-byte cap");
}
