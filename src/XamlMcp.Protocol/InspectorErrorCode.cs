namespace XamlMcp.Protocol;

/// <summary>
/// Application-level JSON-RPC error codes (design §4/§6/§7.1).
/// Values are wire contract - never renumber.
/// </summary>
public enum InspectorErrorCode
{
    /// <summary>Request's snapshotId is not the current snapshot - re-query.</summary>
    StaleSnapshot = 1001,
    /// <summary>Node was collected or detached - re-query.</summary>
    StaleNode = 1002,
    /// <summary>UI thread did not accept the operation in time; nothing mutated.</summary>
    AppUnresponsive = 1003,
    /// <summary>Operation timed out after it started; the mutation may still apply.</summary>
    OutcomeIndeterminate = 1004,
    /// <summary>Response would exceed the transport cap.</summary>
    TooLarge = 1005,
    /// <summary>Value kind has no mutation codec.</summary>
    NotSettable = 1006,
    /// <summary>Command's CanExecute returned false.</summary>
    CannotExecute = 1007,
    /// <summary>Node has several command slots; the request must select one.</summary>
    AmbiguousCommand = 1008,
    /// <summary>Connection has not authenticated; it will be closed.</summary>
    Unauthenticated = 1009,
    /// <summary>Search query is outside the supported subset.</summary>
    InvalidQuery = 1010,
    /// <summary>Request names a method the agent does not implement.</summary>
    MethodNotFound = 1011,
    /// <summary>Request uses a predicate or feature this agent's framework does not support.</summary>
    UnsupportedCapability = 1012,
}

/// <summary>Canonical kebab-case names for <see cref="InspectorErrorCode"/> values.</summary>
public static class InspectorErrorCodeNames
{
    /// <summary>Returns the kebab-case wire name for <paramref name="code"/> (e.g. "stale-node").</summary>
    public static string Name(InspectorErrorCode code)
        => System.Text.Json.JsonNamingPolicy.KebabCaseLower.ConvertName(code.ToString());
}
