namespace XamlMcp.Protocol;

/// <summary>Request for the input RPC: routed-event injection by default, or raw when Mechanism is "raw".</summary>
public sealed record InputRequest
{
    /// <summary>Target node; null means position on the primary root.</summary>
    public TargetDto? Target { get; init; }

    /// <summary>Resolved UI-thread-only reference; never serialized.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public NodeRef? Ref { get; init; }

    /// <summary>The input kind: <c>click</c> | <c>move</c> | <c>wheel</c> | <c>key</c> | <c>type</c>.</summary>
    public string Kind { get; init; } = "";

    /// <summary>Root coordinates; required when <see cref="Ref"/> is null for click/move/wheel.</summary>
    public double? X { get; init; }

    /// <summary>Root coordinates; required when <see cref="Ref"/> is null for click/move/wheel.</summary>
    public double? Y { get; init; }

    /// <summary>Click: <c>left</c> | <c>right</c> | <c>middle</c>.</summary>
    public string Button { get; init; } = "left";

    /// <summary>Click: baked into the press args (no repeat loop).</summary>
    public int ClickCount { get; init; } = 1;

    /// <summary>Wheel delta on the X axis.</summary>
    public double DeltaX { get; init; }

    /// <summary>Wheel delta on the Y axis.</summary>
    public double DeltaY { get; init; }

    /// <summary>A protocol key name; agents map unavailable defined names to unsupported-capability.</summary>
    public string? Key { get; init; }

    /// <summary>Key: <c>down</c> | <c>up</c> | <c>press</c> (= down+up).</summary>
    public string Direction { get; init; } = "press";

    /// <summary>Type: the text to insert.</summary>
    public string? Text { get; init; }

    /// <summary>Comma list of <c>control</c>|<c>shift</c>|<c>alt</c>|<c>meta</c>.</summary>
    public string Modifiers { get; init; } = "";

    /// <summary><c>routed</c> | <c>raw</c> (raw is capability-gated).</summary>
    public string Mechanism { get; init; } = "routed";

    /// <summary>Observation options; null means observe with defaults.</summary>
    public ObserveOptionsDto? Observe { get; init; }
}

/// <summary>Result of the input RPC: which mechanism ran, the receiving element, and the observation payload.</summary>
public sealed record InputResult(string Mechanism, string Kind, string? TargetType,
    string? TargetName, ChangeDigestDto? Digest = null, ObservedSnapshotDto? Snapshot = null,
    FailureCursorDto? FailureCursor = null);
