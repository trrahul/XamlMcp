using Microsoft.Maui.Controls;
using XamlMcp.Maui.Nodes;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Maui.Values;

/// <summary>Nearest-first public MAUI resource dictionary enumeration.</summary>
public sealed class MauiResourceService
{
    private const int MaxKeyLength = 256;
    private readonly MauiNodeRegistry _nodes;
    private readonly Func<ResourceDictionary?> _applicationResources;

    /// <summary>Creates a service over the current application resources.</summary>
    public MauiResourceService(
        MauiNodeRegistry nodes,
        Func<ResourceDictionary?>? applicationResources = null)
    {
        _nodes = nodes ?? throw new ArgumentNullException(nameof(nodes));
        _applicationResources = applicationResources
            ?? (static () => Application.Current?.Resources);
    }

    /// <summary>Returns effective logical resources in nearest-first order.</summary>
    public ResourcesResult GetResources(ResourcesRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.MaxResources <= 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                "MaxResources must be positive.");
        }

        Element? element = null;
        if (request.Ref is { } reference)
        {
            element = _nodes.Resolve(reference) as Element;
        }

        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        var rows = new List<ResourceInfoDto>();
        var truncated = false;
        foreach (var (dictionary, definedIn) in Scopes(element))
        {
            foreach (var (key, value) in Enumerate(
                         dictionary,
                         new HashSet<ResourceDictionary>(ReferenceEqualityComparer.Instance)))
            {
                if (!seenKeys.Add(key))
                {
                    continue;
                }
                if (rows.Count >= request.MaxResources)
                {
                    truncated = true;
                    break;
                }
                rows.Add(new ResourceInfoDto(
                    StringifyKey(key),
                    definedIn,
                    MauiValueCodec.Encode(value)));
            }
            if (truncated)
            {
                break;
            }
        }

        return new ResourcesResult(rows, truncated);
    }

    private IEnumerable<(ResourceDictionary Dictionary, string DefinedIn)> Scopes(Element? start)
    {
        var visited = new HashSet<Element>(ReferenceEqualityComparer.Instance);
        for (var current = start;
             current is not null && visited.Add(current);
             current = current.Parent)
        {
            if (current is VisualElement visual)
            {
                yield return (visual.Resources, current.GetType().Name);
            }
        }

        if (_applicationResources() is { } application)
        {
            yield return (application, "Application");
        }
    }

    private static IEnumerable<(string Key, object? Value)> Enumerate(
        ResourceDictionary dictionary,
        ISet<ResourceDictionary> visited)
    {
        if (!visited.Add(dictionary))
        {
            yield break;
        }
        foreach (var key in dictionary.Keys)
        {
            object? value;
            try
            {
                value = dictionary[key];
            }
            catch (Exception exception)
            {
                value = $"<{exception.GetType().Name} while reading resource>";
            }
            yield return (key, value);
        }
        foreach (var merged in dictionary.MergedDictionaries.Reverse())
        {
            foreach (var entry in Enumerate(merged, visited))
            {
                yield return entry;
            }
        }
    }

    private static string StringifyKey(string key)
    {
        return key.Length <= MaxKeyLength ? key : key[..MaxKeyLength];
    }
}
