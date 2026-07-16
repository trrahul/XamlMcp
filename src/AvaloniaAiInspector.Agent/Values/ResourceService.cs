using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using AvaloniaAiInspector.Agent.Nodes;
using AvaloniaAiInspector.Protocol;
using AvaloniaAiInspector.Protocol.JsonRpc;

namespace AvaloniaAiInspector.Agent.Values;

/// <summary>M4 Task 5: node/app-scoped resource enumeration with nearest-wins shadowing.</summary>
public sealed class ResourceService(NodeRegistry nodes)
{
    // Cap on MergedDictionaries recursion depth (Controller resolutions, Task 5 brief) - guards
    // against a merged-dictionary cycle turning enumeration unbounded.
    private const int MergedDictionaryDepthCap = 8;

    /// <summary>Executes one getResources read. UI thread only.</summary>
    /// <exception cref="InspectorRpcException">
    /// <see cref="InspectorErrorCode.InvalidQuery"/> if <c>request.MaxResources</c> is not
    /// positive; staleness codes from <see cref="NodeRegistry.Resolve"/> if <c>request.Ref</c>
    /// targets a snapshot/node that is no longer current.
    /// </exception>
    public ResourcesResult GetResources(ResourcesRequest request)
    {
        if (request.Ref is { } nodeRef)
        {
            // Staleness must be checked before MaxResources (codebase convention, spec order):
            // a stale Ref reports StaleSnapshot/StaleNode even when MaxResources is also invalid.
            var node = nodes.Resolve(nodeRef);

            if (request.MaxResources <= 0)
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.InvalidQuery, "MaxResources must be positive.");
            }

            // Value resolution runs from a single fixed vantage point per Task 5's controller
            // resolutions: the node itself (falling back to Application.Current for a resolved
            // node that is not itself a resource host), with the node's own ActualThemeVariant -
            // never the per-definition-host variant used while enumerating candidate keys below.
            var lookupHost = node as IResourceHost ?? Application.Current;
            var lookupVariant = (node as StyledElement)?.ActualThemeVariant;

            return Collect(HostChain(node), lookupHost, lookupVariant, request.MaxResources);
        }

        if (request.MaxResources <= 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, "MaxResources must be positive.");
        }

        // App scope (Ref null): enumerate Application.Current only - never node/ancestors.
        if (Application.Current is not { } application)
        {
            return new ResourcesResult(Array.Empty<ResourceInfoDto>(), Truncated: false);
        }

        // Value resolution vantage is the application itself, so its lookup variant must be its
        // own ActualThemeVariant (finding 1) - reuse the same GetHostThemeVariant used below to
        // pick each host's ThemeDictionaries entry during enumeration, not a hardcoded null.
        return Collect(
            new object[] { application }, application, GetHostThemeVariant(application), request.MaxResources);
    }

    // Nearest-first host chain for node scope (Task 5 brief): the node itself, then its logical
    // ancestors, then Application.Current - each contributes candidate keys in that priority
    // order for the nearest-wins shadowing pass in Collect.
    private static IEnumerable<object> HostChain(AvaloniaObject node)
    {
        if (node is StyledElement styled)
        {
            yield return styled;

            foreach (var ancestor in ((ILogical)styled).GetLogicalAncestors())
            {
                if (ancestor is StyledElement ancestorStyled)
                {
                    yield return ancestorStyled;
                }
            }
        }

        if (Application.Current is { } application)
        {
            yield return application;
        }
    }

    private static ResourcesResult Collect(
        IEnumerable<object> hosts, IResourceHost? lookupHost, ThemeVariant? lookupVariant, int maxResources)
    {
        var seen = new HashSet<object>();
        var rows = new List<ResourceInfoDto>();
        var truncated = false;

        foreach (var host in hosts)
        {
            if (truncated)
            {
                break;
            }

            var definedIn = host is Application ? "Application" : host.GetType().Name;
            var hostVariant = GetHostThemeVariant(host);

            foreach (var key in EnumerateHostKeys(host, hostVariant))
            {
                if (!seen.Add(key))
                {
                    // Nearest-wins shadowing: a key already contributed by a nearer host (or an
                    // earlier source within the same host - its own Resources before its Styles)
                    // keeps that source's row - this occurrence is a shadowed duplicate, not a
                    // new row.
                    continue;
                }

                if (rows.Count >= maxResources)
                {
                    truncated = true;
                    break;
                }

                rows.Add(BuildRow(lookupHost, lookupVariant, key, definedIn));
            }
        }

        return new ResourcesResult(rows, truncated);
    }

    // Only StyledElement and Application host a Resources dictionary (verified fact: neither
    // IResourceHost nor IResourceNode declares a Resources property - it is concrete surface on
    // each type individually).
    private static IResourceDictionary? GetHostResources(object host)
        => host switch
        {
            StyledElement styled => styled.Resources,
            Application application => application.Resources,
            _ => null,
        };

    // Only StyledElement and Application expose a Styles collection (verified fact, both lines:
    // _reference/*/src/Avalonia.Base/StyledElement.cs and
    // _reference/*/src/Avalonia.Controls/Application.cs both declare `public Styles Styles`).
    private static Styles? GetHostStyles(object host)
        => host switch
        {
            StyledElement styled => styled.Styles,
            Application application => application.Styles,
            _ => null,
        };

    private static ThemeVariant? GetHostThemeVariant(object host)
        => host switch
        {
            StyledElement styled => styled.ActualThemeVariant,
            Application application => application.ActualThemeVariant,
            _ => null,
        };

    // Per host (Task 5 brief + fix #2a): the host's own Resources dictionary first (direct keys,
    // MergedDictionaries, then ThemeDictionaries - see EnumerateKeys), then resource dictionaries
    // owned by the host's Styles collection - the Styles collection's own Resources (verified
    // fact: Avalonia.Styling.Styles has a public Resources property), then each individual Style's
    // own Resources (via StyleBase - also concrete surface, not declared on IResourceHost/
    // IResourceNode). Same MergedDictionaries/depth discipline as the host's own dictionary, but
    // no ThemeDictionaries walk for Styles/Style resources - out of scope for this fix.
    private static IEnumerable<object> EnumerateHostKeys(object host, ThemeVariant? hostVariant)
    {
        if (GetHostResources(host) is { } resources)
        {
            foreach (var key in EnumerateKeys(resources, hostVariant))
            {
                yield return key;
            }
        }

        if (GetHostStyles(host) is { } styles)
        {
            foreach (var key in EnumerateOwnAndMergedKeys(styles.Resources))
            {
                yield return key;
            }

            foreach (var style in styles)
            {
                if (style is Style ownStyle)
                {
                    foreach (var key in EnumerateOwnAndMergedKeys(ownStyle.Resources))
                    {
                        yield return key;
                    }
                }
            }
        }
    }

    // Per element (Task 5 brief): direct Resources keys first, then MergedDictionaries
    // recursively, then the ThemeDictionaries entries (see EnumerateThemeDictionaryKeys).
    private static IEnumerable<object> EnumerateKeys(IResourceDictionary resources, ThemeVariant? hostVariant)
    {
        foreach (var key in EnumerateOwnAndMergedKeys(resources))
        {
            yield return key;
        }

        foreach (var key in EnumerateThemeDictionaryKeys(resources, hostVariant))
        {
            yield return key;
        }
    }

    private static IEnumerable<object> EnumerateOwnAndMergedKeys(IResourceDictionary resources)
    {
        foreach (var key in resources.Keys)
        {
            yield return key;
        }

        foreach (var key in EnumerateMergedKeys(resources.MergedDictionaries, depth: 1))
        {
            yield return key;
        }
    }

    // Fix #2(b): resolves both the host's exact ActualThemeVariant entry and (Avalonia's own
    // lookup fallback - verified fact: ThemeVariant resolution walks up through BaseVariant,
    // ending at Default) the ThemeVariant.Default entry. Before this fix, a key declared only
    // under Default never surfaced in getResources while the host's ActualThemeVariant was
    // anything else (e.g. Dark), even though TryFindResource itself would still resolve it via
    // that same fallback at read time. Nearest-wins dedup in Collect already keeps only one row if
    // the same key appears in both dictionaries.
    // Known remaining gap, by design: a custom variant's full inherited-BaseVariant chain (a
    // variant other than Default) is not walked here - getResources' key enumeration is a
    // nearest-wins summary of declared dictionaries, not a reimplementation of the full resolver.
    private static IEnumerable<object> EnumerateThemeDictionaryKeys(
        IResourceDictionary resources, ThemeVariant? hostVariant)
    {
        if (hostVariant is { } variant && TryGetThemeDictionary(resources, variant, out var exact))
        {
            foreach (var key in exact.Keys)
            {
                yield return key;
            }
        }

        if (TryGetThemeDictionary(resources, ThemeVariant.Default, out var fallback))
        {
            foreach (var key in fallback.Keys)
            {
                yield return key;
            }
        }
    }

    private static bool TryGetThemeDictionary(
        IResourceDictionary resources, ThemeVariant variant, out IResourceDictionary dictionary)
    {
        if (resources.ThemeDictionaries.TryGetValue(variant, out var provider)
            && provider is IResourceDictionary found)
        {
            dictionary = found;
            return true;
        }

        dictionary = null!;
        return false;
    }

    private static IEnumerable<object> EnumerateMergedKeys(IList<IResourceProvider> mergedDictionaries, int depth)
    {
        if (depth > MergedDictionaryDepthCap)
        {
            yield break;
        }

        foreach (var provider in mergedDictionaries)
        {
            if (provider is not IResourceDictionary dictionary)
            {
                continue;
            }

            foreach (var key in dictionary.Keys)
            {
                yield return key;
            }

            foreach (var key in EnumerateMergedKeys(dictionary.MergedDictionaries, depth + 1))
            {
                yield return key;
            }
        }
    }

    private static ResourceInfoDto BuildRow(IResourceHost? lookupHost, ThemeVariant? variant, object key, string definedIn)
    {
        var value = lookupHost is not null && lookupHost.TryFindResource(key, variant, out var resolved)
            ? ValueCodec.Encode(resolved)
            : ValueCodec.Encode(null);

        return new ResourceInfoDto(StringifyKey(key), definedIn, value);
    }

    // Invariant ToString, exception-safe: resource keys are caller-supplied and can throw or
    // return null from ToString() - degrade to a type-name placeholder rather than aborting the
    // whole read (Task 5 brief; same posture as ValueCodec.SafeToString, different placeholder
    // shape per the brief's literal spec: "<TypeName>").
    private static string StringifyKey(object key)
    {
        try
        {
            var text = key is IFormattable formattable
                ? formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture)
                : key.ToString();
            return text ?? $"<{key.GetType().Name}>";
        }
        catch (Exception)
        {
            return $"<{key.GetType().Name}>";
        }
    }
}
