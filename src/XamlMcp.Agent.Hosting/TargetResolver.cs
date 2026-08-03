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

/// <summary>The non-throwing outcome of probing a live-tree locator.</summary>
public sealed record TargetProbeResult<TNode>(
    TNode? Node,
    NodeRef? Reference,
    int TotalMatches,
    IReadOnlyList<TargetCandidateDto> Candidates)
    where TNode : class;

/// <summary>Resolves exact references and live-tree locators on the caller's UI thread.</summary>
public sealed class TargetResolver<TNode> where TNode : class
{
    /// <summary>Maximum candidates included in an ambiguity payload.</summary>
    public const int MaximumCandidates = 8;
    /// <summary>Maximum nodes inspected by one locator resolution.</summary>
    public const int MaximumTraversal = 10_000;
    /// <summary>Maximum length of candidate type, name, automation id, or text.</summary>
    public const int MaximumCandidateStringLength = 256;
    /// <summary>Maximum style classes included for one candidate.</summary>
    public const int MaximumCandidateStyleClasses = 8;
    /// <summary>Maximum length of one candidate style class.</summary>
    public const int MaximumCandidateStyleClassLength = 128;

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

        return Record(ResolveLocatorNode(target, new TraversalBudget()).Node);
    }

    /// <summary>
    /// Probes a live-tree locator without treating zero or several matches as errors.
    /// Malformed locators and traversal-limit failures retain normal resolver errors.
    /// </summary>
    public TargetProbeResult<TNode> ProbeLocator(TargetDto target, bool includeCandidates = true)
    {
        ArgumentNullException.ThrowIfNull(target);
        var match = MatchLocator(
            target,
            new TraversalBudget(),
            probeScopes: true,
            includeCandidates,
            countAllIndexedMatches: true);
        return new TargetProbeResult<TNode>(
            match.Selected?.Node,
            match.Selected is null ? null : Record(match.Selected.Node),
            match.TotalMatches,
            match.Candidates);
    }

    /// <summary>
    /// Probes an exact reference or locator. Stale exact references and unresolved locator scopes
    /// are observed as absent; malformed targets and traversal failures remain typed errors.
    /// </summary>
    public TargetProbeResult<TNode> Probe(TargetDto target, bool includeCandidates = true)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.SnapshotId is null && target.NodeId is null)
        {
            return ProbeLocator(target, includeCandidates);
        }
        if (target.SnapshotId is not { } snapshotId || target.NodeId is not { } nodeId
            || HasLocator(target))
        {
            throw Invalid("target must contain either snapshotId/nodeId or locator fields, not both");
        }

        var reference = new NodeRef(snapshotId, nodeId);
        try
        {
            var budget = new TraversalBudget();
            var node = _registry.Resolve(reference);
            if (!IsReachable(node, budget))
            {
                return new TargetProbeResult<TNode>(null, null, 0, []);
            }
            return new TargetProbeResult<TNode>(node, reference, 1, []);
        }
        catch (InspectorRpcException exception) when (
            exception.Code is InspectorErrorCode.StaleNode or InspectorErrorCode.StaleSnapshot)
        {
            return new TargetProbeResult<TNode>(null, null, 0, []);
        }
    }

    private TraversalEntry ResolveNode(TargetDto target, TraversalBudget budget)
    {
        if (target.SnapshotId is not null || target.NodeId is not null)
        {
            if (target.SnapshotId is not { } snapshotId || target.NodeId is not { } nodeId
                || HasLocator(target))
            {
                throw Invalid("target must contain either snapshotId/nodeId or locator fields, not both");
            }
            var node = _registry.Resolve(new NodeRef(snapshotId, nodeId));
            return new TraversalEntry(node, _describe(node), null);
        }

        return ResolveLocatorNode(target, budget);
    }

    private TraversalEntry ResolveLocatorNode(TargetDto target, TraversalBudget budget)
    {
        var match = MatchLocator(
            target,
            budget,
            probeScopes: false,
            includeCandidates: true,
            countAllIndexedMatches: false);
        if (match.Selected is not null) return match.Selected;
        if (target.Nth is { } nth)
        {
            throw Invalid($"locator nth {nth} exceeds {match.TotalMatches} matches");
        }
        if (match.TotalMatches == 0) throw Invalid("locator matched no nodes");

        throw new InspectorRpcException(
            InspectorErrorCode.AmbiguousTarget,
            $"locator matched {match.TotalMatches} nodes; add within or nth",
            new AmbiguousTargetDetails(match.TotalMatches, match.Candidates));
    }

    private LocatorMatch MatchLocator(
        TargetDto target,
        TraversalBudget budget,
        bool probeScopes,
        bool includeCandidates,
        bool countAllIndexedMatches)
    {
        if (target.SnapshotId is not null || target.NodeId is not null
            || !HasCriterion(target) || target.Nth < 0)
        {
            throw Invalid("locator needs automationId, name, type, text, or styleClass; nth must be non-negative");
        }

        IReadOnlyList<TNode> roots = _roots();
        TargetDisambiguatorDto? initialAncestor = null;
        if (target.Within is not null)
        {
            TraversalEntry? selectedWithin;
            if (probeScopes)
            {
                var within = ProbeScope(target.Within, budget, includeCandidates);
                if (within.Selected is null)
                {
                    return new LocatorMatch(null, within.TotalMatches, within.Candidates);
                }
                selectedWithin = within.Selected;
            }
            else
            {
                selectedWithin = ResolveNode(target.Within, budget);
            }
            roots = _children(selectedWithin.Node);
            initialAncestor = ToDisambiguator(selectedWithin.Info) ?? selectedWithin.NearestNamedAncestor;
        }

        if (target.Nth is { } nth)
        {
            var indexedTotalMatches = 0;
            TraversalEntry? selected = null;
            foreach (var entry in Traverse(roots, budget, initialAncestor))
            {
                if (!Matches(entry.Info, target)) continue;
                if (indexedTotalMatches++ == nth)
                {
                    selected = entry;
                    if (!countAllIndexedMatches) return new LocatorMatch(entry, indexedTotalMatches, []);
                }
            }
            return new LocatorMatch(selected, indexedTotalMatches, []);
        }

        var matches = new List<TraversalEntry>();
        var totalMatches = 0;
        TraversalEntry? unique = null;
        foreach (var entry in Traverse(roots, budget, initialAncestor))
        {
            if (!Matches(entry.Info, target)) continue;
            totalMatches++;
            unique ??= entry;
            if (matches.Count < MaximumCandidates) matches.Add(entry);
        }
        if (totalMatches <= 1)
        {
            return new LocatorMatch(unique, totalMatches, []);
        }

        return new LocatorMatch(
            null,
            totalMatches,
            includeCandidates ? BuildCandidates(matches) : []);
    }

    private LocatorMatch ProbeScope(
        TargetDto target,
        TraversalBudget budget,
        bool includeCandidates)
    {
        if (target.SnapshotId is not null || target.NodeId is not null)
        {
            if (target.SnapshotId is not { } snapshotId || target.NodeId is not { } nodeId
                || HasLocator(target))
            {
                throw Invalid("target must contain either snapshotId/nodeId or locator fields, not both");
            }

            try
            {
                var node = _registry.Resolve(new NodeRef(snapshotId, nodeId));
                return IsReachable(node, budget)
                    ? new LocatorMatch(new TraversalEntry(node, _describe(node), null), 1, [])
                    : new LocatorMatch(null, 0, []);
            }
            catch (InspectorRpcException exception) when (
                exception.Code is InspectorErrorCode.StaleNode or InspectorErrorCode.StaleSnapshot)
            {
                return new LocatorMatch(null, 0, []);
            }
        }

        return MatchLocator(
            target,
            budget,
            probeScopes: true,
            includeCandidates,
            countAllIndexedMatches: true);
    }

    private bool IsReachable(TNode target, TraversalBudget budget)
    {
        var roots = _roots();
        var seen = new HashSet<TNode>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<TNode>();
        for (var index = roots.Count - 1; index >= 0; index--)
        {
            stack.Push(roots[index]);
        }
        while (stack.TryPop(out var node))
        {
            if (!seen.Add(node)) continue;
            budget.Visit();
            if (ReferenceEquals(node, target)) return true;
            var children = _children(node);
            for (var index = children.Count - 1; index >= 0; index--)
            {
                stack.Push(children[index]);
            }
        }
        return false;
    }

    private IReadOnlyList<TargetCandidateDto> BuildCandidates(IEnumerable<TraversalEntry> matches)
    {
        var ambiguitySnapshotId = _registry.BeginSnapshot();
        return matches.Select(match =>
                new TargetCandidateDto(
                    new NodeRef(ambiguitySnapshotId, _registry.Record(match.Node)),
                    Bound(match.Info.Type)!,
                    Bound(match.Info.Name),
                    Bound(match.Info.AutomationId),
                    Bound(match.Info.Text),
                    match.Info.StyleClasses.Take(MaximumCandidateStyleClasses)
                        .Select(value => Bound(value, MaximumCandidateStyleClassLength)!)
                        .ToArray(),
                    match.NearestNamedAncestor))
            .ToArray();
    }

    private NodeRef Record(TNode node)
    {
        var snapshotId = _registry.HasCurrentSnapshot
            ? _registry.CurrentSnapshotId
            : _registry.BeginSnapshot();
        return new NodeRef(snapshotId, _registry.Record(node));
    }

    private IEnumerable<TraversalEntry> Traverse(
        IReadOnlyList<TNode> roots,
        TraversalBudget budget,
        TargetDisambiguatorDto? initialAncestor)
    {
        var seen = new HashSet<TNode>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<TraversalFrame>();
        stack.Push(new TraversalFrame(roots, 0, initialAncestor));
        while (stack.TryPop(out var frame))
        {
            if (frame.Index >= frame.Nodes.Count) continue;
            var node = frame.Nodes[frame.Index];
            if (frame.Index + 1 < frame.Nodes.Count)
            {
                stack.Push(frame with { Index = frame.Index + 1 });
            }
            if (!seen.Add(node)) continue;
            budget.Visit();
            var info = _describe(node);
            yield return new TraversalEntry(node, info, frame.Ancestor);
            var childAncestor = ToDisambiguator(info) ?? frame.Ancestor;
            var children = _children(node);
            if (children.Count > 0)
            {
                stack.Push(new TraversalFrame(children, 0, childAncestor));
            }
        }
    }

    private static TargetDisambiguatorDto? ToDisambiguator(TargetNodeInfo info)
        => string.IsNullOrEmpty(info.AutomationId) && string.IsNullOrEmpty(info.Name)
            ? null
            : new TargetDisambiguatorDto(Bound(info.Type)!, Bound(info.Name), Bound(info.AutomationId));

    private static string? Bound(string? value, int maximumLength = MaximumCandidateStringLength)
        => value is null || value.Length <= maximumLength
            ? value
            : ProtocolText.TruncateDisplay(value, maximumLength - 1);

    private sealed class TraversalBudget
    {
        private int _visited;

        public void Visit()
        {
            if (++_visited <= MaximumTraversal) return;
            throw new InspectorRpcException(
                InspectorErrorCode.TooLarge,
                $"locator traversal exceeded {MaximumTraversal} visited nodes");
        }
    }

    private readonly record struct TraversalFrame(
        IReadOnlyList<TNode> Nodes,
        int Index,
        TargetDisambiguatorDto? Ancestor);

    private sealed record TraversalEntry(
        TNode Node,
        TargetNodeInfo Info,
        TargetDisambiguatorDto? NearestNamedAncestor);

    private sealed record LocatorMatch(
        TraversalEntry? Selected,
        int TotalMatches,
        IReadOnlyList<TargetCandidateDto> Candidates);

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
