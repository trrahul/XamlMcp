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
        var pending = new Stack<(TNode Node, string ParentPath, int SiblingIndex)>();
        for (var index = roots.Count - 1; index >= 0; index--)
        {
            pending.Push((roots[index], "", index));
        }

        var truncated = false;
        while (pending.TryPop(out var item))
        {
            if (facts.Count >= MaxNodes)
            {
                truncated = true;
                break;
            }

            if (facts.ContainsKey(item.Node))
            {
                continue;
            }

            var type = item.Node.GetType().Name;
            var name = getName(item.Node);
            var path = item.ParentPath + (string.IsNullOrEmpty(name)
                ? $"/{type}[{item.SiblingIndex}]"
                : $"/{type}#{name}");
            facts[item.Node] = createFacts(item.Node, path, type, name);

            var children = getChildren(item.Node);
            for (var index = children.Count - 1; index >= 0; index--)
            {
                pending.Push((children[index], path, index));
            }
        }

        return (facts, truncated);
    }
}
