using System.Globalization;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.WinUI.Assets;

/// <summary>Enumerates and opens files below one unpackaged application asset root.</summary>
public sealed class WinUiAssetService
{
    private const string Prefix = "xamlmcp-asset:///";
    private const int MaxAssets = 10_000;
    private readonly string _root;
    private readonly string _rootPrefix;
    private readonly object _gate = new();
    private IReadOnlyDictionary<string, string> _issued =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Creates the production service over the publish output's Assets directory.</summary>
    public WinUiAssetService()
        : this(Path.Combine(AppContext.BaseDirectory, "Assets"))
    {
    }

    /// <summary>Creates a deterministic service over an explicit asset root.</summary>
    public WinUiAssetService(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        _root = Path.GetFullPath(root);
        _rootPrefix = _root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
    }

    /// <summary>Returns sorted opaque identifiers for files currently below the asset root.</summary>
    public AssetsResult GetAssets()
    {
        var issued = new Dictionary<string, string>(StringComparer.Ordinal);
        if (Directory.Exists(_root))
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                IgnoreInaccessible = true,
            };
            foreach (var path in Directory.EnumerateFiles(_root, "*", options))
            {
                var fullPath = Path.GetFullPath(path);
                if (!IsContained(fullPath) || ContainsReparsePoint(fullPath))
                {
                    continue;
                }
                var relative = Path.GetRelativePath(_root, fullPath);
                var identifier = Prefix + string.Join(
                    "/",
                    relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                        .Select(Uri.EscapeDataString));
                issued.TryAdd(identifier, fullPath);
                if (issued.Count > MaxAssets)
                {
                    throw new InspectorRpcException(
                        InspectorErrorCode.TooLarge,
                        $"WinUI asset enumeration exceeded {MaxAssets.ToString(CultureInfo.InvariantCulture)} files");
                }
            }
        }
        lock (_gate)
        {
            _issued = issued;
        }
        return new AssetsResult(issued.Keys.Order(StringComparer.Ordinal).ToArray());
    }

    /// <summary>Opens one identifier issued by the most recent enumeration.</summary>
    public OpenAssetResult OpenAsset(OpenAssetRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.MaxBytes <= 0)
        {
            throw Invalid("maxBytes must be positive");
        }
        string path;
        lock (_gate)
        {
            if (!_issued.TryGetValue(request.Uri, out path!))
            {
                throw Invalid("asset id was not issued by the current WinUI enumeration");
            }
        }

        var fullPath = Path.GetFullPath(path);
        if (!IsContained(fullPath) || ContainsReparsePoint(fullPath) || !File.Exists(fullPath))
        {
            throw Invalid("the enumerated WinUI asset is no longer available");
        }
        var info = new FileInfo(fullPath);
        var cap = Math.Min(request.MaxBytes, ResponseLimits.MaxBytes);
        if (info.Length > cap)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"WinUI asset exceeds the {cap.ToString(CultureInfo.InvariantCulture)}-byte cap");
        }
        byte[] data;
        try
        {
            data = File.ReadAllBytes(fullPath);
        }
        catch (Exception)
        {
            throw Invalid("the enumerated WinUI asset is no longer available");
        }
        if (data.LongLength != info.Length || data.Length > cap)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"WinUI asset changed while reading or exceeded the {cap.ToString(CultureInfo.InvariantCulture)}-byte cap");
        }
        return new OpenAssetResult(request.Uri, ContentTypeFor(fullPath), data.LongLength, data);
    }

    private bool IsContained(string path)
        => string.Equals(path, _root, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(_rootPrefix, StringComparison.OrdinalIgnoreCase);

    private bool ContainsReparsePoint(string path)
    {
        for (var current = path; current is not null && IsContained(current); current = Path.GetDirectoryName(current))
        {
            try
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                {
                    return true;
                }
            }
            catch (Exception)
            {
                return true;
            }
            if (string.Equals(current, _root, StringComparison.OrdinalIgnoreCase))
            {
                break;
            }
        }
        return false;
    }

    private static string ContentTypeFor(string path)
        => Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            ".ico" => "image/x-icon",
            ".svg" => "image/svg+xml",
            ".xaml" => "application/xaml+xml",
            ".txt" => "text/plain",
            ".json" => "application/json",
            _ => "application/octet-stream",
        };

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);
}
