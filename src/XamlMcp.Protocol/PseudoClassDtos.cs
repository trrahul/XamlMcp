namespace XamlMcp.Protocol;

/// <summary>Request for the pseudoClass RPC.</summary>
public sealed record PseudoClassRequest
{
    /// <summary>The node to toggle the pseudo-class on; must resolve to a <c>StyledElement</c>.</summary>
    public TargetDto Target { get; init; } = new();

    /// <summary>Resolved UI-thread-only reference; never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public NodeRef Ref { get; init; }

    /// <summary>The pseudo-class name, e.g. ":pressed" or "pressed"; a missing leading ':' is added.</summary>
    public string Name { get; init; } = "";

    /// <summary>True adds the pseudo-class, false removes it.</summary>
    public bool On { get; init; }

    /// <summary>Observation options; null means observe with defaults.</summary>
    public ObserveOptionsDto? Observe { get; init; }
}

/// <summary>Result of the pseudoClass RPC: the node's Classes after the toggle, plus the observation payload.</summary>
public sealed record PseudoClassResult(IReadOnlyList<string> Classes,
    ChangeDigestDto? Digest = null, ObservedSnapshotDto? Snapshot = null,
    FailureCursorDto? FailureCursor = null);
