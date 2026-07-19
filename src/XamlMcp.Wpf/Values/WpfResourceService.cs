using System.Collections;
using System.Globalization;
using System.Windows;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Wpf.Nodes;

namespace XamlMcp.Wpf.Values;

/// <summary>Nearest-first public WPF resource dictionary enumeration.</summary>
public sealed class WpfResourceService
{
    private const int MaxKeyLength = 256;
    private readonly WpfNodeRegistry _nodes;
    private readonly Func<ResourceDictionary?> _applicationResources;

    /// <summary>Creates a service using the current WPF application for app resources.</summary>
    public WpfResourceService(
        WpfNodeRegistry nodes,
        Func<ResourceDictionary?>? applicationResources = null)
    {
        _nodes = nodes ?? throw new ArgumentNullException(nameof(nodes));
        _applicationResources = applicationResources
            ?? (static () => Application.Current?.Resources);
    }

    /// <summary>Returns effective resource keys in WPF lookup precedence.</summary>
    public ResourcesResult GetResources(ResourcesRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        DependencyObject? node = null;
        if (request.Ref is { } nodeRef)
        {
            node = _nodes.Resolve(nodeRef);
        }
        if (request.MaxResources <= 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery,
                "MaxResources must be positive.");
        }

        var scopes = node is null
            ? Array.Empty<(ResourceDictionary Dictionary, string DefinedIn)>()
            : ElementScopes(node).ToArray();
        var application = _applicationResources();
        var seenKeys = new HashSet<object>();
        var seenDictionaries = new HashSet<ResourceDictionary>(ReferenceEqualityComparer.Instance);
        var rows = new List<ResourceInfoDto>();
        var truncated = false;

        foreach (var (dictionary, definedIn) in scopes.AppendApplication(application))
        {
            foreach (var (key, value) in Enumerate(dictionary, seenDictionaries))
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
                    WpfValueCodec.Encode(value)));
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
        for (DependencyObject? current = start;
             current is not null && visited.Add(current);
             current = LogicalTreeHelper.GetParent(current))
        {
            var resources = current switch
            {
                FrameworkElement element => element.Resources,
                FrameworkContentElement content => content.Resources,
                _ => null,
            };
            if (resources is not null)
            {
                yield return (resources, current.GetType().Name);
            }
        }

        var window = Window.GetWindow(start);
        if (window is not null && visited.Add(window))
        {
            yield return (window.Resources, window.GetType().Name);
        }
    }

    private static IEnumerable<(object Key, object? Value)> Enumerate(
        ResourceDictionary dictionary,
        ISet<ResourceDictionary> visited)
    {
        if (!visited.Add(dictionary))
        {
            yield break;
        }
        foreach (var key in dictionary.Keys.Cast<object>())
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
        for (var index = dictionary.MergedDictionaries.Count - 1; index >= 0; index--)
        {
            foreach (var entry in Enumerate(dictionary.MergedDictionaries[index], visited))
            {
                yield return entry;
            }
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

internal static class WpfResourceScopeExtensions
{
    public static IEnumerable<(ResourceDictionary Dictionary, string DefinedIn)> AppendApplication(
        this IEnumerable<(ResourceDictionary Dictionary, string DefinedIn)> scopes,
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
}
