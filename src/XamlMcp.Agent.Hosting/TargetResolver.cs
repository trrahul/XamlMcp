using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Agent.Hosting;

/// <summary>Framework-neutral metadata used by durable locator matching.</summary>
public sealed record TargetNodeInfo(
    string Type,
    string? Name,
    string? AutomationId,
    string? Text,
    IReadOnlyList<string> StyleClasses);

/// <summary>Resolves exact references and live-tree locators on the caller's UI thread.</summary>
public sealed class TargetResolver<TNode> where TNode : class
{
    /// <summary>Maximum candidates included in an ambiguity payload.</summary>
    public const int MaximumCandidates = 8;

    private readonly NodeRegistry<TNode> _registry;
    private readonly Func<IReadOnlyList<TNode>> _roots;
    private readonly Func<TNode, IReadOnlyList<TNode>> _children;
    private readonly Func<TNode, TargetNodeInfo> _describe;

    /// <summary>Creates a resolver over framework-provided tree and metadata adapters.</summary>
    public TargetResolver(
        NodeRegistry<TNode> registry,
        Func<IReadOnlyList<TNode>> roots,
        Func<TNode, IReadOnlyList<TNode>> children,
        Func<TNode, TargetNodeInfo> describe)
    {
        _registry = registry;
        _roots = roots;
        _children = children;
        _describe = describe;
    }

    /// <summary>Resolves an exact reference or live-tree locator.</summary>
    public NodeRef Resolve(TargetDto target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.SnapshotId is not null || target.NodeId is not null)
        {
            if (target.SnapshotId is not { } snapshotId || target.NodeId is not { } nodeId
                || HasLocator(target))
            {
                throw Invalid("target must contain either snapshotId/nodeId or locator fields, not both");
            }
            var exact = new NodeRef(snapshotId, nodeId);
            _registry.Resolve(exact);
            return exact;
        }

        if (!HasCriterion(target) || target.Nth < 0)
        {
            throw Invalid("locator needs automationId, name, type, text, or styleClass; nth must be non-negative");
        }

        IReadOnlyList<TNode> roots = _roots();
        if (target.Within is not null)
        {
            var within = _registry.Resolve(Resolve(target.Within));
            roots = _children(within);
        }

        var matches = Traverse(roots).Where(node => Matches(_describe(node), target)).ToArray();
        if (target.Nth is { } nth)
        {
            if (nth >= matches.Length) throw Invalid($"locator nth {nth} exceeds {matches.Length} matches");
            return Record(matches[nth]);
        }
        if (matches.Length == 0) throw Invalid("locator matched no nodes");
        if (matches.Length == 1) return Record(matches[0]);

        var ambiguitySnapshotId = _registry.BeginSnapshot();
        var candidates = matches.Take(MaximumCandidates).Select(node =>
        {
            var info = _describe(node);
            return new TargetCandidateDto(
                new NodeRef(ambiguitySnapshotId, _registry.Record(node)), info.Type, info.Name,
                info.AutomationId, info.Text, info.StyleClasses);
        }).ToArray();
        throw new InspectorRpcException(
            InspectorErrorCode.AmbiguousTarget,
            $"locator matched {matches.Length} nodes; add within or nth",
            new AmbiguousTargetDetails(matches.Length, candidates));
    }

    private NodeRef Record(TNode node)
    {
        var snapshotId = _registry.BeginSnapshot();
        return new NodeRef(snapshotId, _registry.Record(node));
    }

    private IEnumerable<TNode> Traverse(IReadOnlyList<TNode> roots)
    {
        var seen = new HashSet<TNode>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<TNode>(roots.Reverse());
        while (stack.TryPop(out var node))
        {
            if (!seen.Add(node)) continue;
            yield return node;
            var children = _children(node);
            for (var index = children.Count - 1; index >= 0; index--) stack.Push(children[index]);
        }
    }

    private static bool Matches(TargetNodeInfo node, TargetDto target)
        => (target.AutomationId is null || string.Equals(node.AutomationId, target.AutomationId, StringComparison.Ordinal))
           && (target.Name is null || string.Equals(node.Name, target.Name, StringComparison.Ordinal))
           && (target.Type is null || string.Equals(node.Type, target.Type, StringComparison.OrdinalIgnoreCase))
           && (target.Text is null || node.Text?.Contains(target.Text, StringComparison.OrdinalIgnoreCase) == true)
           && (target.StyleClass is null || node.StyleClasses.Contains(target.StyleClass, StringComparer.Ordinal));

    private static bool HasCriterion(TargetDto target)
        => target.AutomationId is not null || target.Name is not null || target.Type is not null
           || target.Text is not null || target.StyleClass is not null;

    private static bool HasLocator(TargetDto target)
        => HasCriterion(target) || target.Within is not null || target.Nth is not null;

    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);
}
