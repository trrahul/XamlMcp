using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.WinUI.Nodes;

/// <summary>Bounded visual traversal, search, ancestors, and snapshot creation for WinUI.</summary>
public sealed class WinUiTreeService
{
    private const int MaxNodesCeiling = 10_000;
    private const int MaxSearchTraversal = 10_000;
    private readonly WinUiNodeRegistry _nodes;
    private readonly WinUiPopupRegistry _roots;

    /// <summary>Creates a tree service over one node and visual-root registry.</summary>
    public WinUiTreeService(WinUiNodeRegistry nodes, WinUiPopupRegistry roots)
    {
        _nodes = nodes ?? throw new ArgumentNullException(nameof(nodes));
        _roots = roots ?? throw new ArgumentNullException(nameof(roots));
    }

    /// <summary>Walks the supported visual forest and mints a new snapshot.</summary>
    public TreeResult GetTree(TreeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Scope == "logical")
        {
            throw Unsupported("tree.logical");
        }
        if (request.Scope != "visual")
        {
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

        IReadOnlyList<DependencyObject> roots = request.Root is { } nodeRef
            ? [_nodes.Resolve(nodeRef)]
            : _roots.GetRoots();
        return BuildTree(
            roots,
            request.Depth ?? TreeRequest.MaximumDepth,
            Math.Min(request.MaxNodes, MaxNodesCeiling));
    }

    /// <summary>Searches the visual forest and records the returned page in a new snapshot.</summary>
    public SearchResult Search(SearchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.StyleClass is not null)
        {
            throw Unsupported("search.styleClass");
        }
        if (request.PseudoClass is not null)
        {
            throw Unsupported("search.pseudoClass");
        }
        if (request.Type is null && request.Name is null && request.Text is null)
        {
            throw Invalid("Search requires at least one supported criterion.");
        }
        if (request.MaxResults < 0 || request.Offset < 0)
        {
            throw Invalid("MaxResults and Offset must not be negative.");
        }

        Func<string, bool> typeMatches = request.TypeMatch switch
        {
            "exact" => type => string.Equals(type, request.Type, StringComparison.OrdinalIgnoreCase),
            "substring" => type => request.Type is null
                || type.Contains(request.Type, StringComparison.OrdinalIgnoreCase),
            _ => throw Invalid($"Unknown type match '{request.TypeMatch}'."),
        };

        var snapshotId = _nodes.BeginSnapshot();
        var matches = new List<DependencyObject>();
        var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<DependencyObject>(_roots.GetRoots().Reverse<DependencyObject>());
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
                    $"WinUI search exceeded {MaxSearchTraversal} visited nodes.");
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

    /// <summary>Returns the nearest-first visual parent chain for a current node.</summary>
    public AncestorsResult GetAncestors(NodeRef nodeRef)
    {
        var node = _nodes.Resolve(nodeRef);
        var ancestors = new List<TreeNodeDto>();
        var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance) { node };
        for (var parent = VisualTreeHelper.GetParent(node);
             parent is not null && visited.Add(parent);
             parent = VisualTreeHelper.GetParent(parent))
        {
            ancestors.Add(BuildFlat(parent));
        }
        return new AncestorsResult(_nodes.CurrentSnapshotId, ancestors);
    }

    /// <summary>Walks an already-resolved subtree and mints a fresh visual snapshot.</summary>
    public TreeResult SnapshotSubtree(DependencyObject root, int maxNodes = 500)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (maxNodes <= 0)
        {
            throw Invalid("MaxNodes must be positive.");
        }
        return BuildTree([root], TreeRequest.MaximumDepth, Math.Min(maxNodes, MaxNodesCeiling));
    }

    private TreeResult BuildTree(IReadOnlyList<DependencyObject> roots, int depth, int maxNodes)
    {
        var snapshotId = _nodes.BeginSnapshot();
        var resultRoots = new List<MutableNode>();
        var created = new List<MutableNode>();
        var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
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
                (pending.Node as FrameworkElement)?.Name,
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

    private bool Matches(DependencyObject node, SearchRequest request, Func<string, bool> typeMatches)
    {
        if (request.Type is not null && !typeMatches(node.GetType().Name))
        {
            return false;
        }
        if (request.Name is not null
            && !string.Equals((node as FrameworkElement)?.Name, request.Name, StringComparison.Ordinal))
        {
            return false;
        }
        if (request.Text is not null)
        {
            var text = WinUiNodeText.Extract(node);
            if (text is null || !text.Contains(request.Text, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        return true;
    }

    private TreeNodeDto BuildFlat(DependencyObject node)
        => new(
            _nodes.Record(node),
            node.GetType().Name,
            (node as FrameworkElement)?.Name,
            GetChildren(node).Count,
            KeyProps(node),
            Children: null);

    private static IReadOnlyList<DependencyObject> GetChildren(DependencyObject node)
    {
        var count = VisualTreeHelper.GetChildrenCount(node);
        var result = new List<DependencyObject>(count);
        var seen = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
        for (var index = 0; index < count; index++)
        {
            var child = VisualTreeHelper.GetChild(node, index);
            if (seen.Add(child))
            {
                result.Add(child);
            }
        }
        return result;
    }

    private static IReadOnlyDictionary<string, string>? KeyProps(DependencyObject node)
    {
        Dictionary<string, string>? properties = null;
        if (node is UIElement { Visibility: not Visibility.Visible })
        {
            (properties ??= new Dictionary<string, string>())["isVisible"] = "false";
        }
        var text = WinUiNodeText.Extract(node);
        if (!string.IsNullOrEmpty(text))
        {
            (properties ??= new Dictionary<string, string>())["text"] = WinUiNodeText.Truncate(text)!;
        }
        return properties;
    }

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);

    private static InspectorRpcException Unsupported(string capability)
        => new(
            InspectorErrorCode.UnsupportedCapability,
            $"WinUI does not support '{capability}' (capability is false).");

    private sealed record PendingNode(DependencyObject Node, MutableNode? Parent, int Depth);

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
