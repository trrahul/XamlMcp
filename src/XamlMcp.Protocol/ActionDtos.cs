namespace XamlMcp.Protocol;

/// <summary>Request for the invokeAction RPC: automation-pattern invocation, plus the command pattern.</summary>
public sealed record ActionRequest
{
    /// <summary>The node to act on.</summary>
    public TargetDto Target { get; init; } = new();

    /// <summary>Resolved UI-thread-only reference; never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public NodeRef Ref { get; init; }

    /// <summary>The automation pattern to invoke, e.g. invoke, toggle, value, expand, select, or command.</summary>
    public string Pattern { get; init; } = "";

    /// <summary>value: Text; rangeValue: Text parsed as double; command: optional parameter override.</summary>
    public ValueDto? Args { get; init; }

    /// <summary>Command-slot selection when ambiguous.</summary>
    public string? CommandProperty { get; init; }

    /// <summary>Command-slot selection when ambiguous.</summary>
    public string? CommandOwner { get; init; }

    /// <summary>Scroll: percent 0..100; null = no scroll (-1).</summary>
    public double? ScrollHorizontal { get; init; }

    /// <summary>Scroll: percent 0..100; null = no scroll (-1).</summary>
    public double? ScrollVertical { get; init; }

    /// <summary>Observation options; null means observe with defaults.</summary>
    public ObserveOptionsDto? Observe { get; init; }
}

/// <summary>Result of the invokeAction RPC: pattern executed, resulting state, and the observation payload.</summary>
public sealed record ActionResult(string Pattern, ValueDto? State,
    ChangeDigestDto? Digest = null, ObservedSnapshotDto? Snapshot = null,
    FailureCursorDto? FailureCursor = null);

/// <summary>One discoverable command slot on a node: an ICommand-typed property plus its optional parameter.</summary>
public sealed record CommandSlotDto(string OwnerType, string CommandProperty,
    string? ParameterProperty, bool CanExecute);
