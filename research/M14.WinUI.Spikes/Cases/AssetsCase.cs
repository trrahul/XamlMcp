using System.Runtime.InteropServices;
using System.Text;

namespace M14.WinUI.Spikes.Cases;

internal sealed class AssetsCase : ISpikeCase
{
    private const string Prefix = "xamlmcp-asset:///Assets/";
    private static readonly IReadOnlyDictionary<string, string> ExpectedContentTypes =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["asset-fixture.xaml"] = "application/xaml+xml",
            ["binary-fixture.bin"] = "application/octet-stream",
            ["image-fixture.svg"] = "image/svg+xml",
            ["text-fixture.txt"] = "text/plain",
        };

    public string Id => "assets";

    public Task RunAsync(SpikeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var packageIdentity = TryGetPackageIdentity();
        SpikeAssert.True(context.DeploymentMode == "unpackaged", "Asset spike only supports unpackaged deployment.");
        SpikeAssert.True(packageIdentity is null, $"Unpackaged process unexpectedly had identity '{packageIdentity}'.");

        var assetsDirectory = Path.Combine(AppContext.BaseDirectory, "Assets");
        SpikeAssert.True(Directory.Exists(assetsDirectory), "Published Assets directory is missing.");
        var identifiers = Directory.EnumerateFiles(assetsDirectory, "*", SearchOption.TopDirectoryOnly)
            .Where(path => ExpectedContentTypes.ContainsKey(Path.GetFileName(path)))
            .Select(path => Prefix + Uri.EscapeDataString(Path.GetFileName(path)))
            .Order(StringComparer.Ordinal)
            .ToArray();
        SpikeAssert.True(identifiers.Length == ExpectedContentTypes.Count, "Asset enumeration omitted a fixture.");

        foreach (var identifier in identifiers)
        {
            var opened = Open(identifier, 1024 * 1024);
            var name = Path.GetFileName(new Uri(identifier).AbsolutePath);
            SpikeAssert.True(opened.Data.Length == opened.Length, $"{identifier} length disagreed with bytes.");
            SpikeAssert.True(opened.ContentType == ExpectedContentTypes[name], $"{identifier} MIME type was wrong.");
            SpikeAssert.True(opened.Data.SequenceEqual(File.ReadAllBytes(Path.Combine(assetsDirectory, name))),
                $"{identifier} did not round-trip exact bytes.");

        }

        var capped = false;
        try
        {
            Open(identifiers[^1], 1);
        }
        catch (InvalidOperationException)
        {
            capped = true;
        }
        SpikeAssert.True(capped, "Asset byte cap did not reject an oversized fixture.");
        AssertRejected(Prefix + "missing.txt");
        AssertRejected(Prefix + "../App.xaml");
        AssertRejected(Prefix + "%2e%2e%2fApp.xaml");
        AssertRejected("file:///Assets/text-fixture.txt");
        return Task.CompletedTask;
    }

    private static string? TryGetPackageIdentity()
    {
        uint length = 0;
        var status = GetCurrentPackageFullName(ref length, null);
        if (status == 15700)
        {
            return null;
        }
        if (status != 122)
        {
            throw new InvalidOperationException($"GetCurrentPackageFullName preflight failed with {status}.");
        }

        var name = new StringBuilder(checked((int)length));
        status = GetCurrentPackageFullName(ref length, name);
        if (status != 0)
        {
            throw new InvalidOperationException($"GetCurrentPackageFullName read failed with {status}.");
        }
        return name.ToString();
    }

    private static OpenedAsset Open(string identifier, int maxBytes)
    {
        if (maxBytes <= 0)
        {
            throw new InvalidOperationException("Asset byte cap must be positive.");
        }
        if (!identifier.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Only agent-issued unpackaged asset identifiers are accepted.");
        }

        var encodedName = identifier[Prefix.Length..];
        var name = Uri.UnescapeDataString(encodedName);
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." ||
            name.Contains('/') || name.Contains('\\') || !ExpectedContentTypes.ContainsKey(name))
        {
            throw new InvalidOperationException("Asset identifier is unknown or contains traversal.");
        }

        var path = Path.Combine(AppContext.BaseDirectory, "Assets", name);
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            throw new InvalidOperationException("Asset does not exist.");
        }
        if (info.Length > maxBytes)
        {
            throw new InvalidOperationException("Asset exceeds the requested byte cap.");
        }

        return new OpenedAsset(ExpectedContentTypes[name], info.Length, File.ReadAllBytes(path));
    }

    private static void AssertRejected(string identifier)
    {
        var rejected = false;
        try
        {
            Open(identifier, 1024 * 1024);
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }
        SpikeAssert.True(rejected, $"Unsafe or missing identifier was accepted: {identifier}");
    }

    private sealed record OpenedAsset(string ContentType, long Length, byte[] Data);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref uint packageFullNameLength, StringBuilder? packageFullName);
}
