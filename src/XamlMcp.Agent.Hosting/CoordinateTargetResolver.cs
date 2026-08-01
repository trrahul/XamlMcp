using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Agent.Hosting;

/// <summary>
/// Resolves a coordinate root without recording a successful match, so the coordinate result
/// can own the call's single fresh snapshot. Ambiguity still records bounded candidate refs.
/// </summary>
public sealed class CoordinateTargetResolver<TNode> where TNode : class
{
    private readonly NodeRegistry<TNode> _registry;
    private readonly Func<IReadOnlyList<TNode>> _roots;
    private readonly Func<TNode, IReadOnlyList<TNode>> _children;
    private readonly Func<TNode, TargetNodeInfo> _describe;

    /// <summary>Creates a resolver over one framework's visual forest.</summary>
    public CoordinateTargetResolver(
        NodeRegistry<TNode> registry,
        Func<IReadOnlyList<TNode>> roots,
        Func<TNode, IReadOnlyList<TNode>> children,
        Func<TNode, TargetNodeInfo> describe)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _roots = roots ?? throw new ArgumentNullException(nameof(roots));
        _children = children ?? throw new ArgumentNullException(nameof(children));
        _describe = describe ?? throw new ArgumentNullException(nameof(describe));
    }

    /// <summary>Resolves an exact reference or one unique locator without recording success.</summary>
    public TNode Resolve(TargetDto target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return ResolveEntry(target, new TraversalBudget()).Node;
    }

    private Entry ResolveEntry(TargetDto target, TraversalBudget budget)
    {
        if (target.SnapshotId is not null || target.NodeId is not null)
        {
            if (target.SnapshotId is not { } snapshotId || target.NodeId is not { } nodeId
                || HasLocator(target))
            {
                throw Invalid("target must contain either snapshotId/nodeId or locator fields, not both");
            }
            var node = _registry.Resolve(new NodeRef(snapshotId, nodeId));
            return new Entry(node, _describe(node), null);
        }

        if (!HasCriterion(target) || target.Nth < 0)
        {
            throw Invalid("locator needs automationId, name, type, text, or styleClass; nth must be non-negative");
        }

        IReadOnlyList<TNode> roots = _roots();
        TargetDisambiguatorDto? initialAncestor = null;
        if (target.Within is not null)
        {
            var within = ResolveEntry(target.Within, budget);
            roots = _children(within.Node);
            initialAncestor = ToDisambiguator(within.Info) ?? within.NearestNamedAncestor;
        }

        if (target.Nth is { } nth)
        {
            var matchIndex = 0;
            foreach (var entry in Traverse(roots, budget, initialAncestor))
            {
                if (!Matches(entry.Info, target)) continue;
                if (matchIndex++ == nth) return entry;
            }
            throw Invalid($"locator nth {nth} exceeds {matchIndex} matches");
        }

        Entry? unique = null;
        var candidates = new List<Entry>();
        var total = 0;
        foreach (var entry in Traverse(roots, budget, initialAncestor))
        {
            if (!Matches(entry.Info, target)) continue;
            total++;
            unique ??= entry;
            if (candidates.Count < TargetResolver<TNode>.MaximumCandidates) candidates.Add(entry);
        }
        if (total == 0) throw Invalid("locator matched no nodes");
        if (total == 1) return unique!;

        var ambiguitySnapshotId = _registry.BeginSnapshot();
        var details = candidates.Select(entry => new TargetCandidateDto(
            new NodeRef(ambiguitySnapshotId, _registry.Record(entry.Node)),
            Bound(entry.Info.Type)!,
            Bound(entry.Info.Name),
            Bound(entry.Info.AutomationId),
            Bound(entry.Info.Text),
            entry.Info.StyleClasses.Take(TargetResolver<TNode>.MaximumCandidateStyleClasses)
                .Select(value => Bound(value, TargetResolver<TNode>.MaximumCandidateStyleClassLength)!)
                .ToArray(),
            entry.NearestNamedAncestor)).ToArray();
        throw new InspectorRpcException(
            InspectorErrorCode.AmbiguousTarget,
            $"locator matched {total} nodes; add within or nth",
            new AmbiguousTargetDetails(total, details));
    }

    private IEnumerable<Entry> Traverse(
        IReadOnlyList<TNode> roots,
        TraversalBudget budget,
        TargetDisambiguatorDto? initialAncestor)
    {
        var seen = new HashSet<TNode>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<Frame>();
        stack.Push(new Frame(roots, 0, initialAncestor));
        while (stack.TryPop(out var frame))
        {
            if (frame.Index >= frame.Nodes.Count) continue;
            var node = frame.Nodes[frame.Index];
            if (frame.Index + 1 < frame.Nodes.Count) stack.Push(frame with { Index = frame.Index + 1 });
            if (!seen.Add(node)) continue;
            budget.Visit();
            var info = _describe(node);
            yield return new Entry(node, info, frame.Ancestor);
            var children = _children(node);
            if (children.Count > 0)
            {
                stack.Push(new Frame(children, 0, ToDisambiguator(info) ?? frame.Ancestor));
            }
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
    private static TargetDisambiguatorDto? ToDisambiguator(TargetNodeInfo info)
        => string.IsNullOrEmpty(info.AutomationId) && string.IsNullOrEmpty(info.Name)
            ? null
            : new TargetDisambiguatorDto(Bound(info.Type)!, Bound(info.Name), Bound(info.AutomationId));
    private static string? Bound(
        string? value,
        int maximumLength = TargetResolver<TNode>.MaximumCandidateStringLength)
        => value is null || value.Length <= maximumLength
            ? value
            : ProtocolText.TruncateDisplay(value, maximumLength - 1);
    private static InspectorRpcException Invalid(string message)
        => new(InspectorErrorCode.InvalidQuery, message);

    private sealed class TraversalBudget
    {
        private int _visited;
        public void Visit()
        {
            if (++_visited <= TargetResolver<TNode>.MaximumTraversal) return;
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"coordinate root traversal exceeded {TargetResolver<TNode>.MaximumTraversal} visited nodes");
        }
    }

    private sealed record Entry(TNode Node, TargetNodeInfo Info, TargetDisambiguatorDto? NearestNamedAncestor);
    private readonly record struct Frame(
        IReadOnlyList<TNode> Nodes,
        int Index,
        TargetDisambiguatorDto? Ancestor);
}
