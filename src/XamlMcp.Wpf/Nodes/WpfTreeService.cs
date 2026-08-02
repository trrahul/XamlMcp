using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using XamlMcp.Agent.Hosting;

namespace XamlMcp.Wpf.Nodes;

/// <summary>Bounded visual/logical traversal, search, ancestors, and snapshot creation for WPF.</summary>
public sealed class WpfTreeService
{
    private const int MaxNodesCeiling = 10_000;
    private const int MaxSearchTraversal = 10_000;
    private readonly WpfNodeRegistry _nodes;
    private readonly IWpfRootsProvider _roots;

    /// <summary>Creates the tree service over one registry and roots source.</summary>
    public WpfTreeService(WpfNodeRegistry nodes, IWpfRootsProvider roots)
    {
        _nodes = nodes ?? throw new ArgumentNullException(nameof(nodes));
        _roots = roots ?? throw new ArgumentNullException(nameof(roots));
    }

    /// <summary>Walks a visual or logical tree and mints a new snapshot.</summary>
    public TreeResult GetTree(TreeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var logical = request.Scope switch
        {
            "visual" => false,
            "logical" => true,
            _ => throw Invalid($"Unknown tree scope '{request.Scope}'."),
        };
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
            logical,
            request.Depth ?? TreeRequest.MaximumDepth,
            Math.Min(request.MaxNodes, MaxNodesCeiling));
        return request.Profile == "semantic" ? SemanticTreeCompactor.Compact(result) : result;
    }

    /// <summary>Walks an already-resolved subtree and mints a fresh visual snapshot.</summary>
    public TreeResult SnapshotSubtree(DependencyObject root, int maxNodes = 500)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (maxNodes <= 0)
        {
            throw Invalid("MaxNodes must be positive.");
        }
        return BuildTree(
            [root],
            logical: false,
            depth: TreeRequest.MaximumDepth,
            Math.Min(maxNodes, MaxNodesCeiling));
    }

    /// <summary>Searches the visual tree and records the requested result page in a new snapshot.</summary>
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
        if (request.StyleClass is not null)
        {
            throw Unsupported("search.styleClass");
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

        var roots = _roots.GetRoots();
        var snapshotId = _nodes.BeginSnapshot();
        var matches = new List<DependencyObject>();
        var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<DependencyObject>(roots.Reverse());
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
                    $"WPF search exceeded {MaxSearchTraversal} visited nodes.");
            }

            if (Matches(node, request, typeMatches))
            {
                matches.Add(node);
            }

            var children = GetChildren(node, logical: false);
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

    /// <summary>Returns the nearest-first visual parent chain for a current node reference.</summary>
    public AncestorsResult GetAncestors(NodeRef nodeRef)
    {
        var node = _nodes.Resolve(nodeRef);
        var ancestors = new List<TreeNodeDto>();
        var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance) { node };
        for (var parent = GetVisualParent(node);
             parent is not null && visited.Add(parent);
             parent = GetVisualParent(parent))
        {
            ancestors.Add(BuildFlat(parent));
        }
        return new AncestorsResult(_nodes.CurrentSnapshotId, ancestors);
    }

    private TreeResult BuildTree(
        IReadOnlyList<DependencyObject> roots,
        bool logical,
        int? depth,
        int maxNodes)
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

            var children = GetChildren(pending.Node, logical);
            var mutable = new MutableNode(
                _nodes.Record(pending.Node),
                TypeName(pending.Node),
                Name(pending.Node),
                children.Count,
                KeyProps(pending.Node),
                includeChildren: children.Count > 0 && pending.Depth != 0);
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
            int? nextDepth = pending.Depth is { } value ? value - 1 : null;
            for (var index = children.Count - 1; index >= 0; index--)
            {
                stack.Push(new PendingNode(children[index], mutable, nextDepth));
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
        if (request.AutomationId is not null
            && !string.Equals(AutomationProperties.GetAutomationId(node), request.AutomationId, StringComparison.Ordinal))
        {
            return false;
        }
        if (request.Type is not null && !typeMatches(TypeName(node)))
        {
            return false;
        }
        if (request.Name is not null
            && !string.Equals(Name(node), request.Name, StringComparison.Ordinal))
        {
            return false;
        }
        if (request.Text is not null)
        {
            var text = WpfNodeText.Extract(node);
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
            TypeName(node),
            Name(node),
            GetChildren(node, logical: false).Count,
            KeyProps(node),
            Children: null);

    private static IReadOnlyList<DependencyObject> GetChildren(DependencyObject node, bool logical)
    {
        var result = new List<DependencyObject>();
        var seen = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
        if (logical)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(node))
            {
                if (child is DependencyObject dependencyObject && seen.Add(dependencyObject))
                {
                    result.Add(dependencyObject);
                }
            }
            return result;
        }

        if (node is Visual or Visual3D)
        {
            var count = VisualTreeHelper.GetChildrenCount(node);
            for (var index = 0; index < count; index++)
            {
                var child = VisualTreeHelper.GetChild(node, index);
                if (seen.Add(child))
                {
                    result.Add(child);
                }
            }
        }

        // Text content elements have no Visual representation, but they are named, inspectable
        // DependencyObjects with public automation peers (for example Hyperlink). Include the
        // TextBlock's public Inline collection alongside its visual children.
        if (node is TextBlock textBlock)
        {
            foreach (Inline inline in textBlock.Inlines)
            {
                if (seen.Add(inline))
                {
                    result.Add(inline);
                }
            }
        }

        return result;
    }

    private static DependencyObject? GetVisualParent(DependencyObject node)
        => node switch
        {
            Visual or Visual3D => VisualTreeHelper.GetParent(node),
            ContentElement content => ContentOperations.GetParent(content)
                ?? (content as FrameworkContentElement)?.Parent,
            _ => null,
        };

    private static string TypeName(DependencyObject node) => node.GetType().Name;

    private static string? Name(DependencyObject node) => WpfNodeText.Name(node);

    private static IReadOnlyDictionary<string, string>? KeyProps(DependencyObject node)
    {
        Dictionary<string, string>? properties = null;
        if (AutomationProperties.GetAutomationId(node) is { Length: > 0 } automationId)
        {
            (properties ??= new Dictionary<string, string>())["automationId"] = automationId;
        }
        if (node is UIElement { Visibility: not Visibility.Visible })
        {
            (properties ??= new Dictionary<string, string>())["isVisible"] = "false";
        }
        var text = WpfNodeText.Extract(node);
        if (!string.IsNullOrEmpty(text))
        {
            (properties ??= new Dictionary<string, string>())["text"] = WpfNodeText.Truncate(text)!;
        }
        return properties;
    }

    /// <summary>Resolves an exact reference or locator against the live visual tree.</summary>
    public NodeRef Resolve(TargetDto target)
    {
        if (UsesStyleClass(target)) throw Unsupported("target.styleClass");
        return new TargetResolver<DependencyObject>(
            _nodes,
            _roots.GetRoots,
            node => GetChildren(node, logical: false),
            node => new TargetNodeInfo(
                TypeName(node), Name(node), AutomationProperties.GetAutomationId(node),
                WpfNodeText.Extract(node), [])).Resolve(target);
    }

    private static bool UsesStyleClass(TargetDto target)
        => target.StyleClass is not null || target.Within is { } within && UsesStyleClass(within);

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);

    private static InspectorRpcException Unsupported(string capability)
        => new(
            InspectorErrorCode.UnsupportedCapability,
            $"WPF does not support '{capability}' (capability is false).");

    private sealed record PendingNode(DependencyObject Node, MutableNode? Parent, int? Depth);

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
