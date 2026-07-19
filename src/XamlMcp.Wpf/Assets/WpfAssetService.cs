using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Resources;
using System.Windows;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Wpf.Assets;

/// <summary>
/// Enumerates SDK-generated WPF resource manifests and opens only agent-issued application pack
/// identifiers. Enumeration relies on the stable compiler <c>AssemblyName.g.resources</c>
/// convention because WPF exposes no public enumeration API.
/// </summary>
public sealed class WpfAssetService
{
    private const int MaxAssemblies = 256;
    private const int MaxAssets = 10_000;
    private readonly Assembly _applicationAssembly;
    private readonly Func<IEnumerable<Assembly>> _referencedAssemblies;
    private readonly Func<string, Stream?> _open;
    private readonly object _issuedGate = new();
    private IReadOnlyDictionary<string, bool> _issuedAssets =
        new Dictionary<string, bool>(StringComparer.Ordinal);

    /// <summary>Creates the production service for the current process entry assembly.</summary>
    public WpfAssetService()
        : this(
            Assembly.GetEntryAssembly()
                ?? throw new InvalidOperationException("The WPF entry assembly is unavailable."),
            DiscoverReferencedAssemblies,
            static identifier => Application.GetResourceStream(
                new Uri(identifier, UriKind.Absolute))?.Stream)
    {
    }

    /// <summary>Creates a deterministic service over explicit assemblies and pack-resource opener.</summary>
    public WpfAssetService(
        Assembly applicationAssembly,
        Func<IEnumerable<Assembly>> referencedAssemblies,
        Func<string, Stream?> open)
    {
        _applicationAssembly = applicationAssembly
            ?? throw new ArgumentNullException(nameof(applicationAssembly));
        _referencedAssemblies = referencedAssemblies
            ?? throw new ArgumentNullException(nameof(referencedAssemblies));
        _open = open ?? throw new ArgumentNullException(nameof(open));
    }

    /// <summary>Returns every generated WPF resource identifier in ordinal order.</summary>
    public AssetsResult GetAssets()
    {
        var assets = CollectAssets();
        lock (_issuedGate)
        {
            _issuedAssets = assets;
        }
        return new AssetsResult(assets.Keys.Order(StringComparer.Ordinal).ToArray());
    }

    private IReadOnlyDictionary<string, bool> CollectAssets()
    {
        var identifiers = new Dictionary<string, bool>(StringComparer.Ordinal);
        var assemblies = CandidateAssemblies().Take(MaxAssemblies + 1).ToArray();
        if (assemblies.Length > MaxAssemblies)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"WPF asset enumeration exceeded {MaxAssemblies} assemblies");
        }

        foreach (var assembly in assemblies)
        {
            foreach (var resource in EnumerateResourcePaths(assembly))
            {
                identifiers.TryAdd(
                    BuildIdentifier(assembly, resource.PublicPath),
                    resource.CompiledBaml);
                if (identifiers.Count > MaxAssets)
                {
                    throw new InspectorRpcException(
                        InspectorErrorCode.TooLarge,
                        $"WPF asset enumeration exceeded {MaxAssets} resources");
                }
            }
        }

        return identifiers;
    }

    /// <summary>Opens one currently enumerated pack identifier through WPF's public resource API.</summary>
    public OpenAssetResult OpenAsset(OpenAssetRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.MaxBytes < 0)
        {
            throw Invalid("maxBytes must be non-negative");
        }
        bool compiledBaml;
        lock (_issuedGate)
        {
            if (!_issuedAssets.TryGetValue(request.Uri, out compiledBaml))
            {
                throw Invalid("asset id was not issued by the current WPF enumeration");
            }
        }

        Stream? stream;
        try
        {
            stream = _open(request.Uri);
        }
        catch (Exception)
        {
            throw Invalid("the enumerated WPF resource is no longer available");
        }
        if (stream is null)
        {
            throw Invalid("the enumerated WPF resource is no longer available");
        }

        using (stream)
        {
            var cap = Math.Min(request.MaxBytes, ResponseLimits.MaxBytes);
            var probe = new byte[cap + 1];
            var total = 0;
            while (total < probe.Length)
            {
                var read = stream.Read(probe, total, probe.Length - total);
                if (read == 0)
                {
                    break;
                }
                total += read;
            }
            if (total > cap)
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.TooLarge,
                    $"WPF asset exceeds the {cap}-byte cap");
            }

            var data = probe[..total];
            return new OpenAssetResult(
                request.Uri,
                ContentTypeFor(request.Uri, compiledBaml),
                data.LongLength,
                data);
        }
    }

    private IEnumerable<Assembly> CandidateAssemblies()
    {
        var seen = new HashSet<Assembly>(ReferenceEqualityComparer.Instance);
        if (!_applicationAssembly.IsDynamic && seen.Add(_applicationAssembly))
        {
            yield return _applicationAssembly;
        }
        foreach (var assembly in _referencedAssemblies())
        {
            if (!assembly.IsDynamic && seen.Add(assembly))
            {
                yield return assembly;
            }
        }
    }

    private static IEnumerable<Assembly> DiscoverReferencedAssemblies()
    {
        var entry = Assembly.GetEntryAssembly();
        if (entry is null)
        {
            yield break;
        }
        foreach (var name in entry.GetReferencedAssemblies())
        {
            Assembly? assembly = null;
            try
            {
                assembly = Assembly.Load(name);
            }
            catch (Exception)
            {
                // A missing optional reference contributes no WPF resources.
            }
            if (assembly is not null)
            {
                yield return assembly;
            }
        }
    }

    private static IReadOnlyList<GeneratedResource> EnumerateResourcePaths(Assembly assembly)
    {
        var name = assembly.GetName().Name;
        if (string.IsNullOrEmpty(name))
        {
            return [];
        }
        ResourceSet? resources = null;
        try
        {
            var manager = new ResourceManager($"{name}.g", assembly);
            resources = manager.GetResourceSet(CultureInfo.InvariantCulture, true, false);
            if (resources is null)
            {
                return [];
            }
            var paths = new List<GeneratedResource>();
            foreach (DictionaryEntry entry in resources)
            {
                if (entry.Key is string path)
                {
                    var compiledBaml = path.EndsWith(".baml", StringComparison.OrdinalIgnoreCase);
                    paths.Add(new GeneratedResource(
                        compiledBaml ? path[..^5] + ".xaml" : path,
                        compiledBaml));
                }
            }
            return paths;
        }
        catch (Exception)
        {
            // Assemblies without a generated WPF manifest, or with an unreadable optional
            // resource set, contribute no identifiers and must not break app-wide enumeration.
            return [];
        }
        finally
        {
            resources?.Dispose();
        }
    }

    private string BuildIdentifier(Assembly assembly, string path)
    {
        var escapedPath = string.Join(
            "/",
            path.Split('/').Select(Uri.EscapeDataString));
        var assemblyName = Uri.EscapeDataString(assembly.GetName().Name ?? string.Empty);
        var text = ReferenceEquals(assembly, _applicationAssembly)
            ? $"pack://application:,,,/{escapedPath}"
            : $"pack://application:,,,/{assemblyName};component/{escapedPath}";
        return text;
    }

    private static string ContentTypeFor(string identifier, bool compiledBaml)
        => compiledBaml
            ? "application/octet-stream"
            : Path.GetExtension(identifier).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            ".ico" => "image/x-icon",
            ".svg" => "image/svg+xml",
            ".xaml" => "application/xaml+xml",
            ".txt" => "text/plain",
            _ => "application/octet-stream",
        };

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);

    private sealed record GeneratedResource(string PublicPath, bool CompiledBaml);
}
