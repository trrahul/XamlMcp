namespace XamlMcp.Protocol;

/// <summary>A declared or currently active pseudo-class on a node.</summary>
public sealed record PseudoClassDto(string Name, bool IsActive, bool IsDeclared);

/// <summary>
/// Known pseudo-classes, including inherited declarations and active undeclared names.
/// Inactive, undeclared pseudo-classes cannot be discovered from control metadata.
/// </summary>
public sealed record PseudoClassesResult(IReadOnlyList<PseudoClassDto> PseudoClasses, bool Truncated);

/// <summary>Response bounds for pseudo-class discovery.</summary>
public static class PseudoClassRules
{
    /// <summary>Maximum distinct names returned for one target.</summary>
    public const int MaxClasses = 256;

    /// <summary>Maximum UTF-16 length of a returned name; longer names are omitted, not altered.</summary>
    public const int MaxNameLength = 256;
}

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
