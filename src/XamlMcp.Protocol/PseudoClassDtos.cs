namespace XamlMcp.Protocol;

/// <summary>Request for the pseudoClass RPC (design §8.2). Property-style with init defaults so
/// wire params can omit everything except <see cref="Ref"/> and <see cref="Name"/>.</summary>
public sealed record PseudoClassRequest
{
    /// <summary>The node to toggle the pseudo-class on; must resolve to a <c>StyledElement</c>.</summary>
    public NodeRef Ref { get; init; }

    /// <summary>The pseudo-class name, e.g. <c>":pressed"</c> or <c>"pressed"</c> - a missing
    /// leading <c>':'</c> is added.</summary>
    public string Name { get; init; } = "";

    /// <summary>True adds the pseudo-class, false removes it.</summary>
    public bool On { get; init; }

    /// <summary>§8.5 observation options; null means observe with defaults.</summary>
    public ObserveOptionsDto? Observe { get; init; }
}

/// <summary>Result of the pseudoClass RPC: the node's full <c>Classes</c> list after the toggle,
/// including pseudo-classes (design §8.2 - they share the same underlying list), plus the §8.5
/// observation payload when observe ran.</summary>
public sealed record PseudoClassResult(IReadOnlyList<string> Classes,
    ChangeDigestDto? Digest = null, ObservedSnapshotDto? Snapshot = null);
