namespace XamlMcp.Protocol;

/// <summary>Result of the getAssets RPC: every agent-issued asset identifier, sorted ordinal.</summary>
public sealed record AssetsResult(IReadOnlyList<string> Assets);

/// <summary>Request for the openAsset RPC.</summary>
public sealed record OpenAssetRequest
{
    /// <summary>The opaque identifier returned by getAssets, passed unchanged.</summary>
    public string Uri { get; init; } = "";

    /// <summary>Client-requested cap on bytes read; the server ceiling still applies.</summary>
    public int MaxBytes { get; init; } = 2 * 1024 * 1024;
}

/// <summary>Result of the openAsset RPC: the asset's content, inferred content type, and length.</summary>
public sealed record OpenAssetResult(string Uri, string ContentType, long Length, byte[] Data);
