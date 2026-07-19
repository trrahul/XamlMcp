using System.Collections;
using System.Globalization;
using Microsoft.UI.Xaml;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.WinUI.Nodes;

namespace XamlMcp.WinUI.Values;

/// <summary>Nearest-first bounded public WinUI resource dictionary enumeration.</summary>
public sealed class WinUiResourceService
{
    private const int MaxKeyLength = 256;
    private readonly WinUiNodeRegistry _nodes;
    private readonly Func<ResourceDictionary?> _applicationResources;

    /// <summary>Creates a service using the current WinUI application resources.</summary>
    public WinUiResourceService(
        WinUiNodeRegistry nodes,
        Func<ResourceDictionary?>? applicationResources = null)
    {
        _nodes = nodes ?? throw new ArgumentNullException(nameof(nodes));
        _applicationResources = applicationResources ?? (static () => Application.Current?.Resources);
    }

    /// <summary>Returns unique effective resource keys in nearest-first lookup precedence.</summary>
    public ResourcesResult GetResources(ResourcesRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.MaxResources <= 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                "MaxResources must be positive.");
        }

        var node = request.Ref is { } nodeRef ? _nodes.Resolve(nodeRef) : null;
        var scopes = node is null ? [] : ElementScopes(node).ToArray();
        var activeTheme = node is FrameworkElement element
            ? element.ActualTheme.ToString()
            : Application.Current?.RequestedTheme.ToString() ?? "Default";
        var seenKeys = new HashSet<object>();
        var seenDictionaries = new HashSet<ResourceDictionary>(ReferenceEqualityComparer.Instance);
        var rows = new List<ResourceInfoDto>();
        var truncated = false;

        foreach (var (dictionary, definedIn) in AppendApplication(scopes, _applicationResources()))
        {
            foreach (var (key, value) in Enumerate(dictionary, seenDictionaries, activeTheme))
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
                rows.Add(new ResourceInfoDto(StringifyKey(key), definedIn, WinUiValueCodec.Encode(value)));
            }
            if (truncated)
            {
                break;
            }
        }
        return new ResourcesResult(rows, truncated);
    }

    private static IEnumerable<(ResourceDictionary Dictionary, string DefinedIn)> ElementScopes(
        DependencyObject start)
    {
        var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
        for (var current = start as FrameworkElement;
             current is not null && visited.Add(current);
             current = current.Parent as FrameworkElement)
        {
            yield return (current.Resources, current.GetType().Name);
        }
    }

    private static IEnumerable<(object Key, object? Value)> Enumerate(
        ResourceDictionary dictionary,
        ISet<ResourceDictionary> visited,
        string activeTheme)
    {
        if (!visited.Add(dictionary))
        {
            yield break;
        }
        foreach (var key in dictionary.Keys.Cast<object>())
        {
            yield return (key, SafeRead(dictionary, key));
        }
        for (var index = dictionary.MergedDictionaries.Count - 1; index >= 0; index--)
        {
            foreach (var entry in Enumerate(dictionary.MergedDictionaries[index], visited, activeTheme))
            {
                yield return entry;
            }
        }
        foreach (var key in new[] { activeTheme, "Default" }.Distinct(StringComparer.Ordinal))
        {
            object? themeValue;
            try
            {
                if (!dictionary.ThemeDictionaries.TryGetValue(key, out themeValue))
                {
                    continue;
                }
            }
            catch (Exception) { continue; }
            if (themeValue is ResourceDictionary theme)
            {
                foreach (var entry in Enumerate(theme, visited, activeTheme))
                {
                    yield return entry;
                }
            }
        }
    }

    private static object? SafeRead(ResourceDictionary dictionary, object key)
    {
        try { return dictionary[key]; }
        catch (Exception exception) { return $"<{exception.GetType().Name} while reading resource>"; }
    }

    private static IEnumerable<(ResourceDictionary Dictionary, string DefinedIn)> AppendApplication(
        IEnumerable<(ResourceDictionary Dictionary, string DefinedIn)> scopes,
        ResourceDictionary? application)
    {
        foreach (var scope in scopes)
        {
            yield return scope;
        }
        if (application is not null)
        {
            yield return (application, "Application");
        }
    }

    private static string StringifyKey(object key)
    {
        string text;
        try
        {
            text = key is IFormattable formattable
                ? formattable.ToString(null, CultureInfo.InvariantCulture) ?? $"<{key.GetType().Name}>"
                : key.ToString() ?? $"<{key.GetType().Name}>";
        }
        catch (Exception)
        {
            text = $"<{key.GetType().Name}>";
        }
        return text.Length <= MaxKeyLength ? text : text[..MaxKeyLength];
    }
}
