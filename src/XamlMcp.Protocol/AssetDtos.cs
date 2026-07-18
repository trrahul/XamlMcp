namespace XamlMcp.Protocol;

/// <summary>Result of the getAssets RPC: every discovered <c>avares://</c> URI, sorted ordinal
/// (design §7).</summary>
public sealed record AssetsResult(IReadOnlyList<string> Assets);

/// <summary>Request for the openAsset RPC (design §7).</summary>
public sealed record OpenAssetRequest
{
    /// <summary>The <c>avares://</c> URI to read.</summary>
    public string Uri { get; init; } = "";

    /// <summary>Client-requested cap on bytes read; the server ceiling still applies.</summary>
    public int MaxBytes { get; init; } = 2 * 1024 * 1024;
}

/// <summary>Result of the openAsset RPC: the asset's content, inferred content type, and
/// length (design §7).</summary>
public sealed record OpenAssetResult(string Uri, string ContentType, long Length, byte[] Data);
