namespace XamlMcp.Protocol;

/// <summary>The single base64url encoding used by every instance-id and token minting site
/// (finding 41) - RFC 4648 §5 without padding.</summary>
public static class Base64Url
{
    /// <summary>Encodes <paramref name="bytes"/> as unpadded base64url.</summary>
    public static string Encode(ReadOnlySpan<byte> bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
