using Microsoft.Maui;
using Microsoft.Maui.Controls;
using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Maui.Nodes;

/// <summary>Bounded MAUI logical traversal, search, ancestors, and snapshot creation.</summary>
public sealed class MauiTreeService
{
    private const int MaxNodesCeiling = 10_000;
    private const int MaxSearchTraversal = 10_000;
    private readonly MauiNodeRegistry _nodes;
    private readonly IMauiRootsProvider _roots;

    /// <summary>Creates a logical tree service.</summary>
    public MauiTreeService(MauiNodeRegistry nodes, IMauiRootsProvider roots)
    {
        _nodes = nodes ?? throw new ArgumentNullException(nameof(nodes));
        _roots = roots ?? throw new ArgumentNullException(nameof(roots));
    }

    /// <summary>Walks the MAUI logical tree and mints a new snapshot.</summary>
    public TreeResult GetTree(TreeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        switch (request.Scope)
        {
            case "logical":
                break;
            case "visual":
                throw Unsupported("tree.visual");
            case "native":
                throw Unsupported("tree.native");
            default:
                throw Invalid($"Unknown tree scope '{request.Scope}'.");
        }
        if (request.MaxNodes <= 0)
        {
            throw Invalid("MaxNodes must be positive.");
        }
        if (request.Depth is < 0 or > TreeRequest.MaximumDepth)
        {
            throw Invalid($"Depth must be between 0 and {TreeRequest.MaximumDepth}.");
        }
        if (request.Profile is not ("raw" or "semantic"))
        {
            throw Invalid($"Unknown tree profile '{request.Profile}'.");
        }

        var effectiveRoot = request.Target is null ? request.Root : Resolve(request.Target);
        var roots = effectiveRoot is { } nodeRef
            ? new[] { _nodes.Resolve(nodeRef) }
            : _roots.GetRoots();
        var result = BuildTree(
            roots,
            request.Depth ?? TreeRequest.MaximumDepth,
            Math.Min(request.MaxNodes, MaxNodesCeiling));
        return request.Profile == "semantic" ? SemanticTreeCompactor.Compact(result) : result;
    }

    /// <summary>Searches the logical tree and records the result page in a new snapshot.</summary>
    public SearchResult Search(SearchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.AutomationId is null && request.Type is null && request.Name is null && request.StyleClass is null
            && request.PseudoClass is null && request.Text is null)
        {
            throw Invalid("Search requires at least one criterion.");
        }
        if (request.MaxResults < 0 || request.Offset < 0)
        {
            throw Invalid("MaxResults and Offset must not be negative.");
        }
        if (request.PseudoClass is not null)
        {
            throw Unsupported("search.pseudoClass");
        }

        Func<string, bool> typeMatches = request.TypeMatch switch
        {
            "exact" => type => string.Equals(type, request.Type, StringComparison.OrdinalIgnoreCase),
            "substring" => type => request.Type is null
                || type.Contains(request.Type, StringComparison.OrdinalIgnoreCase),
            _ => throw Invalid($"Unknown type match '{request.TypeMatch}'."),
        };

        var snapshotId = _nodes.BeginSnapshot();
        var matches = new List<IVisualTreeElement>();
        var visited = new HashSet<IVisualTreeElement>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<IVisualTreeElement>(_roots.GetRoots().Reverse());
        while (stack.TryPop(out var node))
        {
            if (!visited.Add(node))
            {
                continue;
            }
            if (visited.Count > MaxSearchTraversal)
            {
                throw new InspectorRpcException(
                    InspectorErrorCode.TooLarge,
                    $"MAUI search exceeded {MaxSearchTraversal} visited nodes.");
            }

            if (Matches(node, request, typeMatches))
            {
                matches.Add(node);
            }

            var children = GetChildren(node);
            for (var index = children.Count - 1; index >= 0; index--)
            {
                stack.Push(children[index]);
            }
        }

        var totalMatches = matches.Count;
        var start = Math.Min(request.Offset, totalMatches);
        var count = Math.Min(request.MaxResults, totalMatches - start);
        var page = new List<TreeNodeDto>(count);
        for (var index = start; index < start + count; index++)
        {
            page.Add(BuildFlat(matches[index]));
        }

        return new SearchResult(
            snapshotId,
            page,
            totalMatches,
            request.Offset,
            request.Offset + page.Count < totalMatches);
    }

    /// <summary>Returns the nearest-first logical parent chain for a current node.</summary>
    public AncestorsResult GetAncestors(NodeRef nodeRef)
    {
        var node = _nodes.Resolve(nodeRef);
        var ancestors = new List<TreeNodeDto>();
        var visited = new HashSet<IVisualTreeElement>(ReferenceEqualityComparer.Instance) { node };
        for (var parent = node.GetVisualParent();
             parent is not null && visited.Add(parent);
             parent = parent.GetVisualParent())
        {
            ancestors.Add(BuildFlat(parent));
        }

        return new AncestorsResult(_nodes.CurrentSnapshotId, ancestors);
    }

    internal TreeResult SnapshotSubtree(IVisualTreeElement root)
        => BuildTree([root], TreeRequest.MaximumDepth, maxNodes: 500);

    private TreeResult BuildTree(
        IReadOnlyList<IVisualTreeElement> roots,
        int depth,
        int maxNodes)
    {
        var snapshotId = _nodes.BeginSnapshot();
        var resultRoots = new List<MutableNode>();
        var created = new List<MutableNode>();
        var visited = new HashSet<IVisualTreeElement>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<PendingNode>();
        for (var index = roots.Count - 1; index >= 0; index--)
        {
            stack.Push(new PendingNode(roots[index], null, depth));
        }

        var truncated = false;
        while (stack.TryPop(out var pending))
        {
            if (!visited.Add(pending.Node))
            {
                continue;
            }
            if (created.Count >= maxNodes)
            {
                truncated = true;
                break;
            }

            var children = GetChildren(pending.Node);
            var mutable = new MutableNode(
                _nodes.Record(pending.Node),
                pending.Node.GetType().Name,
                Name(pending.Node),
                children.Count,
                KeyProps(pending.Node),
                children.Count > 0 && pending.Depth != 0);
            created.Add(mutable);
            if (pending.Parent is null)
            {
                resultRoots.Add(mutable);
            }
            else
            {
                pending.Parent.Children.Add(mutable);
            }

            if (!mutable.IncludeChildren)
            {
                continue;
            }
            for (var index = children.Count - 1; index >= 0; index--)
            {
                stack.Push(new PendingNode(children[index], mutable, pending.Depth - 1));
            }
        }

        for (var index = created.Count - 1; index >= 0; index--)
        {
            var mutable = created[index];
            mutable.Dto = new TreeNodeDto(
                mutable.NodeId,
                mutable.Type,
                mutable.Name,
                mutable.ChildCount,
                mutable.KeyProps,
                mutable.IncludeChildren
                    ? mutable.Children.Select(child => child.Dto!).ToArray()
                    : null);
        }

        return new TreeResult(
            snapshotId,
            resultRoots.Select(root => root.Dto!).ToArray(),
            truncated,
            created.Count);
    }

    private static IReadOnlyList<IVisualTreeElement> GetChildren(IVisualTreeElement node)
        => node.GetVisualChildren();

    private bool Matches(
        IVisualTreeElement node,
        SearchRequest request,
        Func<string, bool> typeMatches)
    {
        if (request.AutomationId is not null
            && !string.Equals((node as Element)?.AutomationId, request.AutomationId, StringComparison.Ordinal))
        {
            return false;
        }
        if (request.Type is not null && !typeMatches(node.GetType().Name))
        {
            return false;
        }
        if (request.Name is not null
            && !string.Equals(Name(node), request.Name, StringComparison.Ordinal))
        {
            return false;
        }
        if (request.StyleClass is not null
            && (node is not StyleableElement styleable
                || styleable.StyleClass is null
                || !styleable.StyleClass.Contains(request.StyleClass, StringComparer.Ordinal)))
        {
            return false;
        }
        if (request.Text is not null)
        {
            var text = MauiNodeText.Extract(node);
            if (text is null || !text.Contains(request.Text, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        return true;
    }

    private TreeNodeDto BuildFlat(IVisualTreeElement node)
        => new(
            _nodes.Record(node),
            node.GetType().Name,
            Name(node),
            GetChildren(node).Count,
            KeyProps(node),
            Children: null);

    private static string? Name(IVisualTreeElement node)
        => node is Element element && !string.IsNullOrEmpty(element.AutomationId)
            ? element.AutomationId
            : null;

    private static IReadOnlyDictionary<string, string>? KeyProps(IVisualTreeElement node)
    {
        Dictionary<string, string>? properties = null;
        if (node is Element { AutomationId.Length: > 0 } automationElement)
        {
            (properties ??= new Dictionary<string, string>())["automationId"] = automationElement.AutomationId;
        }
        if (node is VisualElement { IsVisible: false })
        {
            (properties ??= new Dictionary<string, string>())["isVisible"] = "false";
        }
        if (node is VisualElement { IsEnabled: false })
        {
            (properties ??= new Dictionary<string, string>())["isEnabled"] = "false";
        }
        var text = MauiNodeText.Truncate(MauiNodeText.Extract(node));
        if (!string.IsNullOrEmpty(text))
        {
            (properties ??= new Dictionary<string, string>())["text"] = text;
        }
        return properties;
    }

    /// <summary>Resolves an exact reference or locator against the live logical tree.</summary>
    public NodeRef Resolve(TargetDto target)
        => new TargetResolver<IVisualTreeElement>(
            _nodes,
            _roots.GetRoots,
            GetChildren,
            node => new TargetNodeInfo(
                node.GetType().Name,
                Name(node),
                (node as Element)?.AutomationId,
                MauiNodeText.Extract(node),
                node is StyleableElement { StyleClass: { } classes }
                    ? classes.ToArray()
                    : [])).Resolve(target);

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);

    private static InspectorRpcException Unsupported(string capability)
        => new(
            InspectorErrorCode.UnsupportedCapability,
            $"MAUI does not support '{capability}' (capability is false).");

    private sealed record PendingNode(IVisualTreeElement Node, MutableNode? Parent, int Depth);

    private sealed class MutableNode(
        int nodeId,
        string type,
        string? name,
        int childCount,
        IReadOnlyDictionary<string, string>? keyProps,
        bool includeChildren)
    {
        public int NodeId { get; } = nodeId;
        public string Type { get; } = type;
        public string? Name { get; } = name;
        public int ChildCount { get; } = childCount;
        public IReadOnlyDictionary<string, string>? KeyProps { get; } = keyProps;
        public bool IncludeChildren { get; } = includeChildren;
        public List<MutableNode> Children { get; } = [];
        public TreeNodeDto? Dto { get; set; }
    }
}
