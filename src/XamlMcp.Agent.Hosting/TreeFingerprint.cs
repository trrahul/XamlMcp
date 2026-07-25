namespace XamlMcp.Agent.Hosting;

/// <summary>Shared bounded, reference-keyed tree walk used by every framework's fingerprint capture.</summary>
public static class TreeFingerprint
{
    /// <summary>Hard ceiling on captured nodes per walk.</summary>
    public const int MaxNodes = 10_000;

    /// <summary>Walks every root depth-first, capping at <see cref="MaxNodes"/> and guarding cycles by reference.</summary>
    public static (IReadOnlyDictionary<TNode, TFacts> Facts, bool Truncated) Capture<TNode, TFacts>(
        IReadOnlyList<TNode> roots,
        Func<TNode, string?> getName,
        Func<TNode, IReadOnlyList<TNode>> getChildren,
        Func<TNode, string, string, string?, TFacts> createFacts)
        where TNode : class
    {
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(getName);
        ArgumentNullException.ThrowIfNull(getChildren);
        ArgumentNullException.ThrowIfNull(createFacts);

        var facts = new Dictionary<TNode, TFacts>(ReferenceEqualityComparer.Instance);
        var truncated = false;
        for (var index = 0; index < roots.Count; index++)
        {
            Walk(roots[index], "", index, getName, getChildren, createFacts, facts, ref truncated);
        }

        return (facts, truncated);
    }

    private static void Walk<TNode, TFacts>(
        TNode node,
        string parentPath,
        int siblingIndex,
        Func<TNode, string?> getName,
        Func<TNode, IReadOnlyList<TNode>> getChildren,
        Func<TNode, string, string, string?, TFacts> createFacts,
        Dictionary<TNode, TFacts> facts,
        ref bool truncated)
        where TNode : class
    {
        if (facts.Count >= MaxNodes)
        {
            truncated = true;
            return;
        }

        if (facts.ContainsKey(node))
        {
            return;
        }

        var type = node.GetType().Name;
        var name = getName(node);
        var path = parentPath + (string.IsNullOrEmpty(name)
            ? $"/{type}[{siblingIndex}]"
            : $"/{type}#{name}");
        facts[node] = createFacts(node, path, type, name);

        var children = getChildren(node);
        for (var index = 0; index < children.Count; index++)
        {
            Walk(children[index], path, index, getName, getChildren, createFacts, facts, ref truncated);
        }
    }
}
