using Avalonia;
using Avalonia.Controls;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Avalonia.Nodes;

/// <summary>Searches the visual tree of every app root, recording only matched nodes.</summary>
public sealed partial class TreeService
{
    private const int MaxSearchTraversal = 10_000;

    /// <summary>Executes one search. UI thread only.</summary>
    /// <exception cref="InspectorRpcException">No criterion, invalid TypeMatch, or negative MaxResults/Offset.</exception>
    public SearchResult Search(SearchRequest request)
    {
        if (request.AutomationId is null && request.Type is null && request.Name is null && request.StyleClass is null
            && request.PseudoClass is null && request.Text is null)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, "Search requires at least one criterion.");
        }

        if (request.MaxResults < 0 || request.Offset < 0)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, "MaxResults and Offset must not be negative.");
        }

        // Framework-extension predicates: a framework without the concept reports the capability
        // flag false and rejects the predicate with a typed error.
        if (request.StyleClass is not null && !_searchCapabilities.StyleClass)
        {
            throw new InspectorRpcException(InspectorErrorCode.UnsupportedCapability,
                "This agent's framework does not support the styleClass search predicate " +
                "(capability search.styleClass is false).");
        }

        if (request.PseudoClass is not null && !_searchCapabilities.PseudoClass)
        {
            throw new InspectorRpcException(InspectorErrorCode.UnsupportedCapability,
                "This agent's framework does not support the pseudoClass search predicate " +
                "(capability search.pseudoClass is false).");
        }

        Func<string, bool> typeMatches = request.TypeMatch switch
        {
            "exact" => t => string.Equals(t, request.Type, StringComparison.OrdinalIgnoreCase),
            "substring" => t => t.Contains(request.Type!, StringComparison.OrdinalIgnoreCase),
            _ => throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, $"Unknown type match '{request.TypeMatch}'."),
        };

        // A leading ':' distinguishes pseudo-classes from style classes within the same
        // StyledElement.Classes collection (PseudoClasses is that same collection, cast to a narrower view).
        var pseudoClass = request.PseudoClass is null
            ? null
            : request.PseudoClass.StartsWith(':') ? request.PseudoClass : ":" + request.PseudoClass;

        var snapshotId = nodes.BeginSnapshot();

        var allMatches = CollectMatches(
            roots.GetRoots(), request, typeMatches, pseudoClass);

        var totalMatches = allMatches.Count;
        var page = allMatches.GetRange(
            Math.Min(request.Offset, totalMatches),
            Math.Max(0, Math.Min(request.MaxResults, totalMatches - request.Offset)));

        var matches = new List<TreeNodeDto>(page.Count);
        foreach (var node in page)
        {
            matches.Add(BuildFlatDto(node));
        }

        var truncated = request.Offset + matches.Count < totalMatches;

        return new SearchResult(snapshotId, matches, totalMatches, request.Offset, truncated);
    }

    private List<AvaloniaObject> CollectMatches(
        IReadOnlyList<AvaloniaObject> rootNodes,
        SearchRequest request,
        Func<string, bool> typeMatches,
        string? pseudoClass)
    {
        var matches = new List<AvaloniaObject>();
        var visited = new HashSet<AvaloniaObject>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<AvaloniaObject>();
        for (var index = rootNodes.Count - 1; index >= 0; index--)
        {
            pending.Push(rootNodes[index]);
        }
        while (pending.TryPop(out var node))
        {
            if (!visited.Add(node))
            {
                continue;
            }
            if (visited.Count > MaxSearchTraversal)
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.TooLarge,
                    $"Avalonia search exceeded {MaxSearchTraversal} visited nodes.");
            }
            if (IsMatch(node, request, typeMatches, pseudoClass))
            {
                matches.Add(node);
            }
            var children = GetChildren(node, isLogical: false);
            for (var index = children.Count - 1; index >= 0; index--)
            {
                pending.Push(children[index]);
            }
        }
        return matches;
    }

    private static bool IsMatch(
        AvaloniaObject node, SearchRequest request, Func<string, bool> typeMatches, string? pseudoClass)
    {
        if (request.AutomationId is not null
            && (node is not StyledElement automationElement
                || !string.Equals(
                    global::Avalonia.Automation.AutomationProperties.GetAutomationId(automationElement),
                    request.AutomationId,
                    StringComparison.Ordinal)))
        {
            return false;
        }

        if (request.Type is not null && !typeMatches(TypeName(node)))
        {
            return false;
        }

        if (request.Name is not null && !string.Equals(Name(node), request.Name, StringComparison.Ordinal))
        {
            return false;
        }

        if (request.StyleClass is not null && !HasClass(node, request.StyleClass, pseudo: false))
        {
            return false;
        }

        if (pseudoClass is not null && !HasClass(node, pseudoClass, pseudo: true))
        {
            return false;
        }

        if (request.Text is not null)
        {
            var text = NodeText.Extract(node);
            if (text is null || text.IndexOf(request.Text, StringComparison.OrdinalIgnoreCase) < 0)
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasClass(AvaloniaObject node, string value, bool pseudo)
    {
        if (node is not StyledElement styled)
        {
            return false;
        }

        foreach (var entry in styled.Classes)
        {
            if (entry.StartsWith(':') == pseudo && string.Equals(entry, value, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private TreeNodeDto BuildFlatDto(AvaloniaObject node)
    {
        var id = nodes.Record(node);
        var childCount = GetChildren(node, isLogical: false).Count;
        return new TreeNodeDto(id, TypeName(node), Name(node), childCount, KeyProps(node), Children: null);
    }

    /// <summary>Resolves an exact reference or locator against the live visual tree.</summary>
    public NodeRef Resolve(TargetDto target)
        => new TargetResolver<AvaloniaObject>(
            nodes,
            roots.GetRoots,
            node => GetChildren(node, isLogical: false),
            node => new TargetNodeInfo(
                TypeName(node),
                Name(node),
                node is StyledElement styled
                    ? global::Avalonia.Automation.AutomationProperties.GetAutomationId(styled)
                    : null,
                NodeText.Extract(node),
                node is StyledElement classes
                    ? classes.Classes.Where(value => !value.StartsWith(':')).ToArray()
                    : [])).Resolve(target);
}
