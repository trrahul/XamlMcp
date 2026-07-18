namespace XamlMcp.Protocol;

/// <summary>Request for the invokeAction RPC (design §8.3): mechanism C automation-pattern
/// invocation, plus the explicit <c>command</c> pattern for command-slot execution.</summary>
public sealed record ActionRequest
{
    /// <summary>The node to act on.</summary>
    public NodeRef Ref { get; init; }

    /// <summary>The pattern: <c>invoke</c> | <c>toggle</c> | <c>value</c> | <c>rangeValue</c> |
    /// <c>expand</c> | <c>collapse</c> | <c>select</c> | <c>addToSelection</c> |
    /// <c>removeFromSelection</c> | <c>scroll</c> | <c>command</c>.</summary>
    public string Pattern { get; init; } = "";

    /// <summary>value: <c>Text</c>; rangeValue: <c>Text</c> parsed as double; command: optional
    /// parameter override (<c>Text</c>).</summary>
    public ValueDto? Args { get; init; }

    /// <summary>Command-slot selection when ambiguous.</summary>
    public string? CommandProperty { get; init; }

    /// <summary>Command-slot selection when ambiguous.</summary>
    public string? CommandOwner { get; init; }

    /// <summary>Scroll: percent 0..100; null = no scroll (-1).</summary>
    public double? ScrollHorizontal { get; init; }

    /// <summary>Scroll: percent 0..100; null = no scroll (-1).</summary>
    public double? ScrollVertical { get; init; }

    /// <summary>§8.5 observation options; null means observe with defaults.</summary>
    public ObserveOptionsDto? Observe { get; init; }
}

/// <summary>Result of the invokeAction RPC: the pattern executed and its resulting state, if
/// any (design §8.3), plus the §8.5 observation payload when observe ran.</summary>
public sealed record ActionResult(string Pattern, ValueDto? State,
    ChangeDigestDto? Digest = null, ObservedSnapshotDto? Snapshot = null);

/// <summary>One discoverable command slot on a node: an <c>ICommand</c>-typed property plus its
/// optional parameter property (design §8.3).</summary>
public sealed record CommandSlotDto(string OwnerType, string CommandProperty,
    string? ParameterProperty, bool CanExecute);
